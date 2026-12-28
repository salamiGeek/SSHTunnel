param([Parameter(Mandatory)][string]$AliasName,[Parameter(Mandatory)][int]$RemotePort)
$ErrorActionPreference='Stop'
$zip=Get-Item "$PSScriptRoot\dist\SSHTunnel-Portable-1.1.1-x64.zip"
if((Get-FileHash $zip).Hash -ne (Get-Content "$zip.sha256").Split(' ')[0]){throw 'ZIP mismatch'}
$folder="$PSScriptRoot\bin\验证 绿色版 $([guid]::NewGuid().ToString('N'))"
[IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName,$folder)
$d=Join-Path $folder $zip.BaseName
$exe="$d\SSHTunnel.exe"
if(Test-Path "$d\Data"){throw 'Unexpected data'}
function Start-PortableTest {
    $script:app=Start-Process -FilePath $exe -ArgumentList '--tray' -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 3
    if($app.HasExited){throw 'App exited'}
    foreach($file in 'coreclr.dll','System.Windows.Forms.dll','hostfxr.dll'){
        $module=$app.Modules | Where-Object ModuleName -eq $file
        if(!$module -or !$module.FileName.StartsWith($d)){throw "External runtime $file"}
    }
}
function Wait-PortableTunnel([int]$Previous){
    for($i=0;$i -lt 20;$i++){
        $ssh=Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id) AND Name='ssh.exe'" | Where-Object {$_.ProcessId -ne $Previous -and $_.ExecutablePath -eq "$d\OpenSSH\ssh.exe"}
        if($ssh -and (Get-NetTCPConnection -State Listen -LocalPort $port -OwningProcess $ssh.ProcessId -ErrorAction SilentlyContinue)){
            $result=curl.exe --noproxy '*' -fsS --max-time 6 "http://127.0.0.1:$port/"
            if($LASTEXITCODE -or ($result -join '') -cne ($expected -join '')){throw 'Response mismatch'}
            Write-Host "HTTP response matched. PID $($ssh.ProcessId)"
            return $ssh.ProcessId
        }
        Start-Sleep 1
    }
    Get-Content "$d\Data\tunnel.log" -Tail 4
    throw 'No tunnel'
}
try{
    Start-PortableTest
    if((Get-Content "$d\Data\rules.json" -Raw).Trim() -ne '[]'){throw 'Nonempty defaults'}
    Stop-Process -InputObject $app -Force; $app.WaitForExit()
    'Empty startup and local runtime PASS'
    $expected=curl.exe --noproxy '*' -fsS --max-time 6 "http://127.0.0.1:$RemotePort/"
    if($LASTEXITCODE){throw 'Baseline unavailable'}
    $l=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0);$l.Start();$port=$l.LocalEndpoint.Port;$l.Stop()
    ConvertTo-Json -InputObject @(@{Name='Smoke';Host=$AliasName;Local=$port;Remote=$RemotePort;Auto=$true}) | Set-Content "$d\Data\rules.json"
    Start-PortableTest
    $first=Wait-PortableTunnel 0
    $child=Get-Process -Id $first
    if($child.Path -ne "$d\OpenSSH\ssh.exe"){throw 'Unexpected executable'}
    Stop-Process -InputObject $child -Force
    $second=Wait-PortableTunnel $first
    'Reconnect PASS'
}finally{
    if($app -and !$app.HasExited){Stop-Process -InputObject $app -Force;$app.WaitForExit()}
}
Start-Sleep 1
if(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue){throw 'Port leak'}
'Cleanup PASS'
