# Fresh GitHub-hosted Windows workers only. Never reuse a database or a WSL distribution.
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'The combined receiver check requires a disposable Windows Actions runner.'
}
$archive = Join-Path $env:RUNNER_TEMP 'service-test\rootfs.tar'
if ($env:YR_QA_SHA256 -notmatch '^[a-f0-9]{64}$' -or
    (Get-FileHash $archive -Algorithm SHA256).Hash -ne $env:YR_QA_SHA256) {
    throw 'QA service image checksum mismatch.'
}
$web = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\web')).Path
$id = 'YoursRemotelyQA-' + [guid]::NewGuid().ToString('N')
$temp = Join-Path $env:RUNNER_TEMP $id
$linux = Join-Path $temp 'wsl'
$null = New-Item -ItemType Directory -Path $temp
$wsl = Join-Path $env:SystemRoot 'System32\wsl.exe'
$bin = Join-Path $env:ProgramFiles 'MySQL\MySQL Server 8.4\bin'
if (!(Test-Path (Join-Path $bin 'mysqld.exe'))) {
    $bin = Split-Path (Get-Command mysqld.exe).Source
}
$mysql = Join-Path $bin 'mysqld.exe'
$admin = Join-Path $bin 'mysqladmin.exe'
$node = (Get-Command node.exe).Source
$env:PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
if (!(Test-Path $env:PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH)) { throw 'Expected Chrome on the hosted runner.' }
# Refuse to contact an inherited local service.
foreach ($port in 33316, 36388, 8789, 8790, 5173) {
    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $port)
    try { $probe.Start() } finally { $probe.Stop() }
}

function Start-YoursRemotelyService([string] $File, [string[]] $Options, [bool] $Pipe = $false) {
    $info = [Diagnostics.ProcessStartInfo]::new($File)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $web
    $info.RedirectStandardInput = $Pipe
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    if ($Pipe) { $info.StandardInputEncoding = [Text.UTF8Encoding]::new($false) }
    foreach ($option in $Options) { $info.ArgumentList.Add($option) }
    $process = [Diagnostics.Process]::Start($info)
    # Discard output without echoing credentials, request data or environment values.
    $null = $process.StandardOutput.BaseStream.CopyToAsync([IO.Stream]::Null)
    $null = $process.StandardError.BaseStream.CopyToAsync([IO.Stream]::Null)
    return $process
}
function Wait-YoursRemotelyService([Diagnostics.Process] $Process, [int] $Port, [string] $Name) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($Process.HasExited) { throw "$Name stopped during startup, status $($Process.ExitCode)." }
        $test = [Net.Sockets.TcpClient]::new()
        try {
            $test.Connect('127.0.0.1', $Port)
            return
        } catch [Net.Sockets.SocketException] {
            Start-Sleep -Milliseconds 250
        } finally { $test.Dispose() }
    } while ($watch.Elapsed.TotalSeconds -lt 45)
    throw "$Name did not start."
}
function New-YoursRemotelySecret {
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
}

$imported = $false
$preview = $db = $service = $init = $null
$sql = Join-Path $temp 'initial.sql'
$config = Join-Path $temp 'qa.ini'
try {
    $root = New-YoursRemotelySecret
    $password = New-YoursRemotelySecret
    $data = $temp.Replace('\', '/')
    $base = (Split-Path $bin).Replace('\', '/')
    [IO.File]::WriteAllText($config, @"
[mysqld]
basedir="$base"
datadir="$data/data"
log-error="$data/mysql.log"
bind-address=127.0.0.1
port=33316
mysqlx=0
skip-log-bin
secure-file-priv=NULL
innodb_buffer_pool_size=96M
[client]
protocol=tcp
host=127.0.0.1
port=33316
user=root
password=$root
"@)
    [IO.File]::WriteAllText($sql, @"
ALTER USER 'root'@'localhost' IDENTIFIED BY '$root';
CREATE DATABASE yoursremotely CHARACTER SET utf8mb4;
CREATE USER 'yr_qa'@'127.0.0.1' IDENTIFIED BY '$password';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES, DROP ON yoursremotely.* TO 'yr_qa'@'127.0.0.1';
"@)
    $init = Start-YoursRemotelyService $mysql @("--defaults-file=$config", '--initialize-insecure', "--init-file=$sql")
    if (!$init.WaitForExit(90000) -or $init.ExitCode -ne 0) { throw 'Private MySQL initialization failed.' }
    [IO.File]::Delete($sql)
    $db = Start-YoursRemotelyService $mysql @("--defaults-file=$config")
    Wait-YoursRemotelyService $db 33316 'MySQL'
    Write-Output 'Fresh Windows MySQL instance started on loopback.'

    & $wsl --import $id $linux $archive --version 1
    if ($LASTEXITCODE -ne 0) { throw 'Cannot import the isolated WSL 1 service.' }
    $imported = $true
    $service = Start-YoursRemotelyService $wsl @('--distribution', $id, '--user', 'www-data', '--cd', '/app/backend',
        '--exec', '/bin/sh', '/app/start-service.sh') $true
    $service.StandardInput.NewLine = [string][char]10
    $service.StandardInput.WriteLine($password)
    $service.StandardInput.Close()
    Wait-YoursRemotelyService $service 8789 'WSL HTTP'
    Wait-YoursRemotelyService $service 8790 'WSL gateway'
    $preview = Start-YoursRemotelyService $node @('node_modules/vite/bin/vite.js', 'preview')
    Wait-YoursRemotelyService $preview 5173 'Vite preview'
    $env:YR_TEST_ORIGIN = 'http://127.0.0.1:5173'
    $health = Invoke-RestMethod "$env:YR_TEST_ORIGIN/api/v1/health" -MaximumRedirection 0 -TimeoutSec 6
    if ($health.status -ne 'ready') { throw 'Loopback application unavailable.' }
    Write-Output 'Windows browser origin, PHP API, MySQL, Redis and gateway are ready.'
    dotnet test desktop/YoursRemotely.Tests --no-restore -c Release -p:YoursRemotelyReview=true
    if ($LASTEXITCODE -ne 0) { throw 'Windows live transport tests failed.' }
    $env:YR_WINDOWS_TRAY = '1'
    Push-Location $web
    try {
        & $node node_modules/@playwright/test/cli.js test e2e/windows.spec.ts
        if ($LASTEXITCODE -ne 0) { throw 'Installed Windows receiver and real guest check failed.' }
    } finally {
        Pop-Location
        Remove-Item Env:YR_WINDOWS_TRAY
    }
} finally {
    if ($preview -and !$preview.HasExited) { $preview.Kill($true); $preview.WaitForExit() }
    if ($imported) {
        & $wsl --terminate $id | Out-Null
        & $wsl --unregister $id | Out-Null
        $removed = $LASTEXITCODE -eq 0
    }
    if ($init -and !$init.HasExited) { $init.Kill($true); $init.WaitForExit() }
    if ($db -and !$db.HasExited) {
        $stop = Start-YoursRemotelyService $admin @("--defaults-file=$config", 'shutdown')
        if (!$stop.WaitForExit(20000)) { $stop.Kill() }
        if (!$db.WaitForExit(10000)) { $db.Kill($true); $db.WaitForExit() }
    }
    [IO.File]::Delete($sql)
    [IO.File]::Delete($config)
    if ($imported -and !$removed) { throw 'Temporary WSL instance cleanup failed.' }
}
Write-Output 'The private database stopped and the temporary WSL instance was removed.'
