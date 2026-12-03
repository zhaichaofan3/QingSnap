param([switch]$Small)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $destination = if ($Small) { 'dist\轻截-精简版' } else { 'dist\轻截-Windows-x64' }
    $arguments = @('publish', 'QingSnap.csproj', '-c', 'Release', '-r', 'win-x64', '--nologo', '-o', $destination, '-p:PublishSingleFile=true', '-p:DebugType=embedded')
    if ($Small) { $arguments += @('--self-contained', 'false') }
    else { $arguments += @('--self-contained', 'true', '-p:EnableCompressionInSingleFile=false', '-p:IncludeNativeLibrariesForSelfExtract=true') }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw '打包失败。' }
    $nativeDestination = (Resolve-Path -LiteralPath $destination).Path
    & (Join-Path $PSScriptRoot 'NativeHost\build.ps1') -Destination $nativeDestination
    Copy-Item -LiteralPath '使用说明.txt' -Destination $destination -Force
    Copy-Item -LiteralPath '性能优化报告.md' -Destination $destination -Force
    Copy-Item -LiteralPath 'LICENSE' -Destination $destination -Force
    if (-not $Small) {
        $runtimePackage = Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.netcore.app.runtime.win-x64') -Directory | Sort-Object Name -Descending | Select-Object -First 1
        if ($runtimePackage) {
            Copy-Item -LiteralPath (Join-Path $runtimePackage.FullName 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $destination 'DOTNET-THIRD-PARTY-NOTICES.txt') -Force
            Copy-Item -LiteralPath (Join-Path $runtimePackage.FullName 'LICENSE.TXT') -Destination (Join-Path $destination 'DOTNET-LICENSE.txt') -Force
        }
    }
    Compress-Archive -Path (Join-Path $destination '*') -DestinationPath ($destination + '.zip') -Force
    $project = [xml](Get-Content -LiteralPath 'QingSnap.csproj' -Raw)
    $version = $project.Project.PropertyGroup.Version
    Copy-Item -LiteralPath ($destination + '.zip') -Destination ($destination + '-' + $version + '.zip') -Force
    Write-Output ('已生成：' + (Join-Path $PSScriptRoot $destination))
} finally { Pop-Location }
