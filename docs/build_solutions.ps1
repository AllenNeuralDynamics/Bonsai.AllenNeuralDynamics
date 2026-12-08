# Build Bonsai packages (output goes to ..\artifacts\bin\<project>\release)
dotnet build ..\AllenNeuralDynamics.sln --configuration Release

# Build Harp Interfaces
$harp_solutions = Get-ChildItem "..\docs\harp_devices_src\harp.device.*\software\bonsai\Interface\*.sln"
foreach ($slnPath in $harp_solutions) {
    Write-Host ("Building: " + $slnPath)
    $command = ("msbuild -t:restore " + $slnPath)
    Invoke-Expression $command
    $command = ("msbuild " + $slnPath + " /p:Configuration=Release")
    Invoke-Expression $command
}
