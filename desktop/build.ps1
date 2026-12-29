$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -ne 7) { throw 'PowerShell 7 required.' }
Set-Location -LiteralPath $PSScriptRoot
$root=Split-Path $PSScriptRoot -Parent
$ref=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=(Get-Command csc.exe -ErrorAction Stop).Source
$logdir=Join-Path $PSScriptRoot ('checks\'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $logdir -Force | Out-Null
$log=Join-Path $logdir 'verify.txt'
function Info([string]$line) { $line | Tee-Object -FilePath $log -Append }
function Exec([string]$program,[string[]]$params) {
    Info ("> "+$program+" "+($params -join ' '))
    & $program @params 2>&1 | ForEach-Object { Info "$_" }
    $rc=$LASTEXITCODE
    Info "exit=$rc"
    if ($rc -ne 0) { throw "Stopped: $program returned $rc" }
}
Info 'Offline only: no serial open, no flash, no commands to hardware.'
$base=@('/nologo','/noconfig','/nostdlib+','/deterministic+','/langversion:7.3','/utf8output','/codepage:65001','/optimize+','/warn:4','/warnaserror+','/platform:anycpu')
foreach($n in 'mscorlib','System','System.Core','System.Xml','System.Xaml','System.Management','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') {
    $base+=('/reference:'+(Join-Path $ref ($n+'.dll')))
}
$test=Join-Path $logdir 'ProtocolTests.exe'
Exec $csc ($base+@('/target:exe',"/out:$test",'Control.cs','CoreTests.cs'))
Exec $test @()
$exe=Join-Path $logdir 'Car401.exe'
$files=@('Control.cs','Link.cs','Diagram.cs','Panel.cs','Program.cs')
$resources=@('/resource:Dashboard.xaml,Dashboard.xaml','/resource:..\wiring.png,wiring.png','/win32icon:rover.ico')
Exec $csc ($base+@('/target:winexe',"/out:$exe")+$resources+$files)
$qa=Join-Path $logdir 'WpfChecks.exe'
Exec $csc ($base+@('/target:exe',"/out:$qa")+$resources+$files)
Exec $qa @('--offline-test',$logdir)
$preview=Join-Path $logdir 'release'
$check=Start-Process -FilePath $exe -ArgumentList ('--offline-test "'+$preview+'"') -WindowStyle Hidden -PassThru -Wait
Info ("Release smoke test --offline-test, exit="+$check.ExitCode)
if($check.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $preview 'demo.png'))) {throw 'Release smoke test did not pass.'}
$dest=Join-Path $root '麦轮遥控台.exe'
if(Test-Path -LiteralPath $dest){Copy-Item -LiteralPath $dest -Destination (Join-Path $logdir 'previous.exe')}
Copy-Item -LiteralPath $exe -Destination $dest -Force
foreach($f in @($dest,'Dashboard.xaml','rover.ico','CoreTests.cs','build.ps1','..\wiring.png','..\console.html','..\firmware\car.c','..\firmware\ManualX.hex')+$files) {
    Info ("SHA256 "+(Get-FileHash -LiteralPath $f).Hash+"  "+$f)
}
Info "PASS  $dest"
Info "Evidence  $logdir"
