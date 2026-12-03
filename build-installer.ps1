param([string]$Compiler)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if (-not $Compiler) {
        $candidates = @(
            (Join-Path $PSScriptRoot 'artifacts\installer-tools\inno\ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        )
        $Compiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $Compiler) { $Compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
    }
    if (-not $Compiler -or -not (Test-Path -LiteralPath $Compiler)) {
        throw '请先安装 Inno Setup 6.5 或更新版本，或使用 -Compiler 指定 ISCC.exe。'
    }
    $project = [xml](Get-Content -LiteralPath 'QingSnap.csproj' -Raw)
    $version = [string]$project.Project.PropertyGroup.Version
    $source = Join-Path $PSScriptRoot 'dist\轻截-Windows-x64'
    foreach ($name in @('QingSnap.exe', 'QingSnap.Editor.exe')) {
        $path = Join-Path $source $name
        if (-not (Test-Path -LiteralPath $path)) { throw '请先执行 publish.ps1 生成完整版发布文件。' }
        $fileVersion = (Get-Item -LiteralPath $path).VersionInfo
        $actualVersion = '{0}.{1}.{2}' -f $fileVersion.FileMajorPart, $fileVersion.FileMinorPart, $fileVersion.FileBuildPart
        if ($actualVersion -ne $version) {
            throw ($name + ' 的版本与项目不一致，请重新发布。')
        }
    }
    # Documentation may change after functional verification without rebuilding the tested binaries.
    Copy-Item -LiteralPath '使用说明.txt', '性能优化报告.md' -Destination $source -Force
    & $Compiler ('/DAppVersion=' + $version) ('/DSourceDirectory=' + $source) 'Installer\QingSnap.iss'
    if ($LASTEXITCODE -ne 0) { throw '安装包编译失败。' }
    $output = Join-Path $PSScriptRoot ('dist\轻截-安装包-' + $version + '-x64.exe')
    $hash = Get-FileHash -LiteralPath $output -Algorithm SHA256
    ($hash.Hash + '  ' + (Split-Path $output -Leaf)) | Set-Content -LiteralPath ($output + '.sha256') -Encoding utf8
    Write-Output ('安装包：' + $output)
} finally { Pop-Location }
