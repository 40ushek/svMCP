# Deploy of the MCP server, the controller and the TS2025 bridge in one step, by the order of
# .agents/skills/tekla-bridge/SKILL.md. Stops TeklaMcpServer (the user reconnects it with /mcp
# afterwards), stops the bridge through the controller, builds, copies the three bridge files,
# compares hashes, starts the controller and resumes the bridge.
# -BridgeOnly: for a change in TeklaMcpServer.Api or TeklaBridge only. The server keeps running and
# needs no /mcp reconnect; only the bridge is stopped, rebuilt, copied and resumed.
param([switch]$BridgeOnly)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$ext = "C:\TeklaStructures\2025.0\Environments\common\extensions\svMCP"
$controllerExe = Join-Path $repo "src\TeklaMcpServer\bin\Release\net8.0-windows\controller\TeklaBridge.Controller.exe"

function Send-Controller([string]$Operation) {
    $req = ([ordered]@{ Id = 1; Operation = $Operation; Command = $null; Args = @(); TimeoutMilliseconds = 5000 } | ConvertTo-Json -Compress)
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream(".", "svMcpTeklaBridgeController", [System.IO.Pipes.PipeDirection]::InOut)
    try { $pipe.Connect(3000) } catch { return $null }
    try {
        $writer = New-Object System.IO.StreamWriter($pipe); $writer.AutoFlush = $true
        $reader = New-Object System.IO.StreamReader($pipe)
        $writer.WriteLine($req); return $reader.ReadLine()
    } finally { $pipe.Dispose() }
}

if (-not $BridgeOnly) { Get-Process TeklaMcpServer -ErrorAction SilentlyContinue | Stop-Process -Force }
[void](Send-Controller "stop")
if (-not $BridgeOnly) { Get-Process TeklaBridge.Controller -ErrorAction SilentlyContinue | Stop-Process -Force }
Start-Sleep -Seconds 1
if (Get-Process TeklaBridge -ErrorAction SilentlyContinue) { throw "TeklaBridge.exe is still running; nothing was copied" }

$project = if ($BridgeOnly) { "src\TeklaBridge\TeklaBridge.csproj" } else { "src\TeklaMcpServer\TeklaMcpServer.csproj" }
dotnet build (Join-Path $repo $project) -c Release -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed; nothing was copied" }

$bin = Join-Path $repo "src\TeklaBridge\bin\Release\net48"
foreach ($file in "TeklaBridge.exe", "TeklaMcpServer.Api.dll", "SolidContacts.Core.dll") {
    Copy-Item (Join-Path $bin $file) $ext -Force
    $built = (Get-FileHash (Join-Path $bin $file)).Hash
    $deployed = (Get-FileHash (Join-Path $ext $file)).Hash
    if ($built -ne $deployed) { throw "Hash differs after copy: $file" }
    Write-Output "copied $file $($built.Substring(0, 12))"
}

if (-not $BridgeOnly) { Start-Process -FilePath $controllerExe }
$status = $null
for ($i = 0; $i -lt 10 -and $status -eq $null; $i++) { Start-Sleep -Seconds 1; $status = Send-Controller "status" }
if ($status -eq $null) { throw "Controller did not start" }
Write-Output (Send-Controller "resume")
Write-Output $(if ($BridgeOnly) { "Done. The server was not touched." } else { "Done. Reconnect tekla with /mcp." })
