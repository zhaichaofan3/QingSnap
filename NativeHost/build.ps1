param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference = 'Stop'
$compilerCandidates = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio\2022\*\VC\Tools\MSVC\*\bin\Hostx64\x64\cl.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending
$compiler = $compilerCandidates | Select-Object -First 1
if (-not $compiler) { throw '需要 Visual Studio C++ x64 构建工具。' }
$toolsRoot = Split-Path (Split-Path (Split-Path (Split-Path $compiler.FullName)))
$sdkRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
$sdkVersion = Get-ChildItem (Join-Path $sdkRoot 'Lib') -Directory | Sort-Object Name -Descending | Select-Object -First 1
$sdkIncludes = Join-Path $sdkRoot ('Include\' + $sdkVersion.Name)
$sdkLibraries = Join-Path $sdkRoot ('Lib\' + $sdkVersion.Name)
$resourceCompiler = Join-Path $sdkRoot ('bin\' + $sdkVersion.Name + '\x64\rc.exe')
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$resolvedDestination = (Resolve-Path -LiteralPath $Destination).Path
Push-Location $PSScriptRoot
$previousPath = $env:PATH
try {
    $env:PATH = (Split-Path $compiler.FullName) + ';' + (Split-Path $resourceCompiler) + ';' + $env:PATH
    $resourceOutput = Join-Path $resolvedDestination 'host.res'
    & $resourceCompiler '/nologo' '/c65001' ('/I' + (Join-Path $sdkIncludes 'um')) ('/I' + (Join-Path $sdkIncludes 'shared')) ('/fo' + $resourceOutput) 'host.rc'
    if ($LASTEXITCODE -ne 0) { throw '图标资源编译失败。' }
    $compilerArguments = @('/nologo', '/O1', '/GS', '/MT', '/W4', '/WX', '/utf-8', '/std:c++17', '/EHsc', '/D_WIN32_WINNT=0x0A00',
        ('/I' + (Join-Path $toolsRoot 'include')), ('/I' + (Join-Path $sdkIncludes 'ucrt')), ('/I' + (Join-Path $sdkIncludes 'um')), ('/I' + (Join-Path $sdkIncludes 'shared')),
        ('/Fo' + (Join-Path $resolvedDestination 'host.obj')), 'host.cpp', $resourceOutput,
        '/link', '/SUBSYSTEM:WINDOWS', '/MACHINE:X64', '/DYNAMICBASE', '/NXCOMPAT', '/OPT:REF', '/OPT:ICF', '/MANIFEST:EMBED',
        '/MANIFESTINPUT:..\app.manifest', ('/OUT:' + (Join-Path $resolvedDestination 'QingSnap.exe')),
        ('/LIBPATH:' + (Join-Path $toolsRoot 'lib\x64')), ('/LIBPATH:' + (Join-Path $sdkLibraries 'um\x64')), ('/LIBPATH:' + (Join-Path $sdkLibraries 'ucrt\x64')),
        'user32.lib', 'imm32.lib')
    & $compiler.FullName @compilerArguments
    if ($LASTEXITCODE -ne 0) { throw '托盘程序编译失败。' }
    Remove-Item -LiteralPath $resourceOutput,(Join-Path $resolvedDestination 'host.obj') -Force
} finally { $env:PATH = $previousPath; Pop-Location }
