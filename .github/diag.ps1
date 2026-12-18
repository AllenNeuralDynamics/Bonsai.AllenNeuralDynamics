$ErrorActionPreference = "Continue"
$root = (Get-Location).Path
$libs = @(); Get-ChildItem "$root\artifacts\bin\*\release","$root\artifacts\bin\*\release_net472" -Directory -ErrorAction SilentlyContinue | ForEach-Object { $libs += "--lib"; $libs += $_.FullName }
$head = '<?xml version="1.0" encoding="utf-8"?><WorkflowBuilder Version="2.8.5" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:p1="clr-namespace:AllenNeuralDynamics.Video;assembly=AllenNeuralDynamics.Video" xmlns:spk="clr-namespace:Bonsai.Spinnaker;assembly=Bonsai.Spinnaker" xmlns:harp="clr-namespace:Bonsai.Harp;assembly=Bonsai.Harp" xmlns="https://bonsai-rx.org/2018/workflow"><Workflow><Nodes>'
$tail = '</Nodes><Edges /></Workflow></WorkflowBuilder>'
$variants = [ordered]@{
  A_AindSpinnakerCapture = '<Expression xsi:type="Combinator"><Combinator xsi:type="p1:AindSpinnakerCapture" /></Expression>'
  B_BonsaiSpinnakerCapture = '<Expression xsi:type="Combinator"><Combinator xsi:type="spk:SpinnakerCapture" /></Expression>'
  C_IncludeLogSpinnakerFfmpeg = '<Expression xsi:type="IncludeWorkflow" Path="AllenNeuralDynamics.Video:LogSpinnakerFfmpeg.bonsai" />'
  D_HarpDevice = '<Expression xsi:type="Combinator"><Combinator xsi:type="harp:Device" /></Expression>'
}
foreach ($k in $variants.Keys) {
  $f = "$root\docs\diag_$k.bonsai"; ($head + $variants[$k] + $tail) | Set-Content $f -Encoding UTF8
  $out = & "$root\.bonsai\Bonsai.exe" @libs --export-image "$root\docs\diag_$k.svg" $f 2>&1 | Out-String
  Write-Host "$k => exit $LASTEXITCODE; svg=$(Test-Path "$root\docs\diag_$k.svg") $($out.Trim().Split("`n")[0])"
}
