<#
.SYNOPSIS
    Computes package versions for each package group and selects which projects to pack.

.DESCRIPTION
    Packages in this repository are released in groups. Every packable project declares its group
    with <PackageGroup> in its .csproj, and a group is released by publishing a GitHub release whose
    tag is "<group>/v<version>" (for example "core/v0.6.0").

    Release builds:
      * The released group gets the version from the tag.
      * Every group it depends on (through ProjectReference, transitively) must already have a
        release tag, and its projects must be unchanged since that tag. Those groups get the version
        of their latest tag, so the released packages depend on versions that exist on NuGet.
      * Only the released group's projects are packed.

    Other builds (push, pull request, manual):
      * Every group gets a development version: the next patch after its latest tag, with a
        "-dev.<run number>" suffix (or 0.0.0-dev.<run number> if it has never been released).
      * Every project is packed.

    For each group, the version is exported as CiBuildVersion_<group> (dashes become underscores),
    which build/Common.csproj.targets reads. The projects to pack are written to the
    "pack-projects" output, one path per line.

    Run locally without -GitHub to print what CI would do.
#>
[CmdletBinding()]
param(
    # GitHub event name (release, push, pull_request, workflow_dispatch).
    [string]$EventName = 'push',
    # Release tag, for release events.
    [string]$ReleaseTag = '',
    # Whether the release is marked as a prerelease, for release events.
    [string]$Prerelease = 'false',
    # Workflow run number, used for development versions.
    [int]$RunNumber = 0,
    # Write results to GITHUB_ENV and GITHUB_OUTPUT.
    [switch]$GitHub
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

function Get-RelativePath([string]$path) {
    return [System.IO.Path]::GetRelativePath($repoRoot, $path).Replace('\', '/')
}

# ------------------------------------------------------------------------------------------------
# Discover projects, their groups and their project references
# ------------------------------------------------------------------------------------------------
$projects = @{}
foreach ($file in Get-ChildItem (Join-Path $repoRoot 'src') -Recurse -Filter '*.csproj') {
    [xml]$xml = Get-Content $file.FullName -Raw
    $groupNode = $xml.SelectSingleNode('/Project/PropertyGroup/PackageGroup')
    $group = if ($groupNode) { $groupNode.InnerText.Trim() } else { $null }
    $references = @($xml.SelectNodes('/Project/ItemGroup/ProjectReference/@Include') |
        ForEach-Object { (Resolve-Path (Join-Path $file.DirectoryName $_.Value.Replace('\', '/'))).Path })
    $projects[$file.FullName] = [pscustomobject]@{
        Path       = $file.FullName
        Directory  = $file.DirectoryName
        Group      = $group
        References = $references
    }
}

$groups = @{}
foreach ($project in $projects.Values) {
    if (-not $project.Group) { continue }
    if ($project.Group -notmatch '^[a-z0-9]+(-[a-z0-9]+)*$') {
        throw "PackageGroup '$($project.Group)' of $(Get-RelativePath $project.Path) must be lowercase words separated by dashes."
    }
    if (-not $groups.ContainsKey($project.Group)) { $groups[$project.Group] = [System.Collections.Generic.List[object]]::new() }
    $groups[$project.Group].Add($project)
}

function Get-DependencyGroups([string]$group) {
    $seen = [System.Collections.Generic.HashSet[string]]::new()
    $pending = [System.Collections.Generic.Stack[object]]::new()
    foreach ($project in $groups[$group]) { $pending.Push($project) }
    $visited = [System.Collections.Generic.HashSet[string]]::new()
    while ($pending.Count -gt 0) {
        $project = $pending.Pop()
        if (-not $visited.Add($project.Path)) { continue }
        foreach ($reference in $project.References) {
            $referenced = $projects[$reference]
            if (-not $referenced) { throw "$(Get-RelativePath $project.Path) references $reference, which was not found." }
            if ($referenced.Group -and $referenced.Group -ne $group) { [void]$seen.Add($referenced.Group) }
            $pending.Push($referenced)
        }
    }
    return @($seen)
}

# ------------------------------------------------------------------------------------------------
# Release tags
# ------------------------------------------------------------------------------------------------
$tagPattern = '^(?<group>[a-z0-9]+(-[a-z0-9]+)*)/v(?<version>.+)$'

function ConvertTo-Version([string]$text, [string]$source) {
    $version = $null
    if (-not [System.Management.Automation.SemanticVersion]::TryParse($text, [ref]$version)) {
        throw "'$source' does not contain a valid semantic version."
    }
    if ($version.BuildLabel) { throw "'$source' must not contain build metadata." }
    if ($version.PreReleaseLabel -and $version.PreReleaseLabel -notmatch '^(alpha|beta|rc)\.\d+$') {
        throw "'$source' has prerelease '$($version.PreReleaseLabel)', but only alpha.N, beta.N or rc.N are allowed."
    }
    return $version
}

function Get-LatestTag([string]$group) {
    $latest = $null
    foreach ($tag in @(git -C $repoRoot tag --list "$group/v*")) {
        if (-not $tag) { continue }
        try { $version = ConvertTo-Version $tag.Substring($group.Length + 2) $tag }
        catch { Write-Warning "Ignoring tag '$tag': $($_.Exception.Message)"; continue }
        if (-not $latest -or $version -gt $latest.Version) {
            $latest = [pscustomobject]@{ Tag = $tag; Version = $version }
        }
    }
    return $latest
}

function Get-DevelopmentVersion([string]$group) {
    $latest = Get-LatestTag $group
    if (-not $latest) { return "0.0.0-dev.$RunNumber" }
    $v = $latest.Version
    # A prerelease is followed by its own stable version; a stable release by the next patch.
    $patch = if ($v.PreReleaseLabel) { $v.Patch } else { $v.Patch + 1 }
    return "$($v.Major).$($v.Minor).$patch-dev.$RunNumber"
}

# ------------------------------------------------------------------------------------------------
# Compute versions
# ------------------------------------------------------------------------------------------------
$versions = @{}
$packProjects = @()

if ($EventName -eq 'release') {
    if ($ReleaseTag -notmatch $tagPattern) {
        throw "Release tag '$ReleaseTag' must look like '<group>/v<version>', for example 'core/v0.6.0'."
    }
    $releaseGroup = $Matches['group']
    if (-not $groups.ContainsKey($releaseGroup)) {
        throw "Release tag '$ReleaseTag' names group '$releaseGroup', but no project declares it. Groups: $(($groups.Keys | Sort-Object) -join ', ')."
    }
    $releaseVersion = ConvertTo-Version $Matches['version'] $ReleaseTag
    $isPrerelease = $Prerelease -eq 'true'
    if ([bool]$releaseVersion.PreReleaseLabel -ne $isPrerelease) {
        throw "Release '$ReleaseTag' is $(if ($isPrerelease) { '' } else { 'not ' })marked as a prerelease, but its version says otherwise."
    }

    $problems = @()
    foreach ($dependency in Get-DependencyGroups $releaseGroup) {
        $latest = Get-LatestTag $dependency
        if (-not $latest) {
            $problems += "Group '$dependency' has never been released. Release it before '$releaseGroup'."
            continue
        }
        $directories = @($groups[$dependency] | ForEach-Object { Get-RelativePath $_.Directory })
        git -C $repoRoot diff --quiet $latest.Tag HEAD -- @directories
        if ($LASTEXITCODE -ne 0) {
            $problems += "Group '$dependency' changed since $($latest.Tag). Release it before '$releaseGroup'."
            continue
        }
        $versions[$dependency] = $latest.Version.ToString()
    }
    if ($problems) { throw ("Cannot release '$ReleaseTag':`n  " + ($problems -join "`n  ")) }

    $versions[$releaseGroup] = $releaseVersion.ToString()
    $packProjects = @($groups[$releaseGroup] | ForEach-Object { Get-RelativePath $_.Path })
}
else {
    $packProjects = @($groups.Values | ForEach-Object { $_ } | ForEach-Object { Get-RelativePath $_.Path })
}

# Groups that are neither released nor dependencies still build, so they need a version too.
foreach ($group in $groups.Keys) {
    if (-not $versions.ContainsKey($group)) { $versions[$group] = Get-DevelopmentVersion $group }
}

# ------------------------------------------------------------------------------------------------
# Report
# ------------------------------------------------------------------------------------------------
foreach ($group in $groups.Keys | Sort-Object) {
    Write-Host ("{0,-24} {1}" -f $group, $versions[$group])
}
Write-Host "Projects to pack:"
$packProjects | Sort-Object | ForEach-Object { Write-Host "  $_" }

if ($GitHub) {
    foreach ($group in $groups.Keys) {
        "CiBuildVersion_$($group.Replace('-', '_'))=$($versions[$group])" | Out-File $env:GITHUB_ENV -Append -Encoding utf8
    }
    $delimiter = "EOF_$([guid]::NewGuid().ToString('N'))"
    "pack-projects<<$delimiter" | Out-File $env:GITHUB_OUTPUT -Append -Encoding utf8
    $packProjects | Sort-Object | Out-File $env:GITHUB_OUTPUT -Append -Encoding utf8
    $delimiter | Out-File $env:GITHUB_OUTPUT -Append -Encoding utf8
}
