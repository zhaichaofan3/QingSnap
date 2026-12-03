$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build QingSnap.csproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
    $process = Start-Process -FilePath '.\bin\Release\net10.0-windows\QingSnap.Editor.exe' -ArgumentList @('--self-test', '--output', 'artifacts') -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(60000)) { $process.Kill(); $process.WaitForExit(); throw '验证超时，已关闭本次验证进程。' }
    Get-Content -LiteralPath 'artifacts\test-results.json'
    if ($process.ExitCode -ne 0) { throw '验证未通过。' }
} finally { Pop-Location }
