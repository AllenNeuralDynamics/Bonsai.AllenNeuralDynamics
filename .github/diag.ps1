$root = (Get-Location).Path
$dirs = @(Get-ChildItem "$root\artifacts\bin\*\release*" -Directory | ForEach-Object FullName)
$dirs += Get-ChildItem "$root\.bonsai\Packages" -Recurse -Directory -Filter "net4*" | Where-Object { $_.FullName -match 'lib\\' } | ForEach-Object FullName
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
