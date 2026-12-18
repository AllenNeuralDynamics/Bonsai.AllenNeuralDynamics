$root = (Get-Location).Path
$dirs = @(Get-ChildItem "$root\artifacts\bin\*\release*" -Directory | ForEach-Object FullName)
$dirs += Get-ChildItem "$root\.bonsai\Packages" -Recurse -Directory | Where-Object { $_.FullName -match '(lib\\net4|build\\net4[^\\]*\\x64)[^\\]*$' } | ForEach-Object FullName
$env:PATH += ";" + (($dirs | Where-Object { $_ -match 'x64' }) -join ";")
Write-Host "x64 dirs:"; $dirs | Where-Object { $_ -match 'x64' }
Write-Host "Spinnaker files:"; Get-ChildItem "$root\.bonsai\Packages\Bonsai.Spinnaker*" -Recurse -File | ForEach-Object { $_.FullName.Substring($root.Length) }
Write-Host "Video output:"; Get-ChildItem "$root\artifacts\bin\AllenNeuralDynamics.Video\release" | ForEach-Object Name
$handler = [ResolveEventHandler]{
    param($s, $e)
    $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name + ".dll"
    foreach ($d in $dirs) { $p = Join-Path $d $name; if (Test-Path $p) { return [Reflection.Assembly]::LoadFrom($p) } }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($handler)
foreach ($n in "AllenNeuralDynamics.Video") {
    try {
        $a = [Reflection.Assembly]::LoadFrom("$root\artifacts\bin\$n\release\$n.dll")
        $null = $a.GetTypes(); Write-Host "$n loaded all types OK"
    } catch [Reflection.ReflectionTypeLoadException] {
        Write-Host "$n LOADER EXCEPTIONS:"; $_.Exception.LoaderExceptions | Select-Object -Unique | ForEach-Object { Write-Host "  $($_.Message)" }
    } catch { Write-Host "$n failed: $($_.Exception.Message)" }
}
Write-Host "Packages:"; Get-ChildItem "$root\.bonsai\Packages" -Directory | ForEach-Object Name
Write-Host "Config:"; Select-String -Path "$root\.bonsai\Bonsai.config" -Pattern "Spinnaker" | ForEach-Object { $_.Line.Trim() }
Write-Host "Export Spinnaker workflow verbosely:"
$libs = @(); Get-ChildItem "$root\artifacts\bin\*\release*" -Directory | ForEach-Object { $libs += "--lib"; $libs += $_.FullName }
& "$root\.bonsai\Bonsai.exe" @libs --export-image "$root\docs\diag.svg" "$root\docs\workflows\SaveSpinnakerCamera.bonsai" 2>&1 | Select-Object -First 8
