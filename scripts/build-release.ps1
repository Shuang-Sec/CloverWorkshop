[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version,
    [switch]$SkipInstaller,
    [string]$InnoSetupCompiler
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw -Encoding utf8
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = [string]$props.Project.PropertyGroup.Version
}
if ([string]::IsNullOrWhiteSpace($Version)) { throw '未定义发布版本。' }

$fileVersion = [string]$props.Project.PropertyGroup.FileVersion
if ([string]::IsNullOrWhiteSpace($fileVersion) -or $Version -ne [string]$props.Project.PropertyGroup.Version) {
    $coreVer = ($Version -split '-')[0]
    $fileVersion = "$coreVer.0"
}

function Resolve-InnoSetupCompiler {
    param([string]$ExplicitPath)
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path -LiteralPath $ExplicitPath)) {
            throw "指定的 Inno Setup 编译器不存在：$ExplicitPath"
        }
        return (Resolve-Path -LiteralPath $ExplicitPath).Path
    }
    $cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { return $candidate }
    }
    return $null
}

$isccPath = $null
if (-not $SkipInstaller) {
    $isccPath = Resolve-InnoSetupCompiler -ExplicitPath $InnoSetupCompiler
    if (-not $isccPath) {
        throw '未找到 Inno Setup 6 编译器 (ISCC.exe)。请安装 Inno Setup 6 或传入 -SkipInstaller 仅生成绿色便携 ZIP。'
    }
}

$artifactsRoot = Join-Path $root 'artifacts'
$releaseDir = Join-Path $artifactsRoot "v$Version"
$publishDir = Join-Path $releaseDir 'CloverWorkshop-win-x64'
$zipName = "CloverWorkshop-$Version-win-x64-Portable.zip"
$zipPath = Join-Path $releaseDir $zipName
$setupName = "CloverWorkshop-$Version-win-x64-Setup.exe"
$setupPath = Join-Path $releaseDir $setupName

if (Test-Path -LiteralPath $releaseDir) {
    throw "输出目录 artifacts/v$Version 已存在，请先人工归档或使用干净工作副本。"
}

& (Join-Path $PSScriptRoot 'Test-ReleasePrivacy.ps1') -Mode Source
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

Push-Location $root
try {
    dotnet restore DeltaCrafter.sln --configfile nuget.config -p:RestorePackagesWithLockFile=true -p:RestoreLockedMode=true
    if ($LASTEXITCODE -ne 0) { throw '依赖还原失败。' }
    dotnet build DeltaCrafter.sln -c Release -p:Platform=x64 --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release 构建失败。' }
    dotnet test tests/DeltaCrafter.Core.Tests/DeltaCrafter.Core.Tests.csproj -c Release -p:Platform=x64 --no-build --no-restore
    if ($LASTEXITCODE -ne 0) { throw '回归测试失败。' }
    dotnet publish src/DeltaCrafter.App/DeltaCrafter.App.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:Version=$Version --no-restore -o $publishDir
    if ($LASTEXITCODE -ne 0) { throw '自包含发布失败。' }

    Copy-Item -LiteralPath README.md, README.en.md, CHANGELOG.md, LICENSE, THIRD-PARTY-NOTICES.md -Destination $publishDir
    Copy-Item -LiteralPath licenses -Destination $publishDir -Recurse
    Copy-Item -LiteralPath docs -Destination $publishDir -Recurse

    & (Join-Path $PSScriptRoot 'Test-ReleasePrivacy.ps1') -Mode Package -Path $publishDir

    Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zipPath -CompressionLevel Optimal
    $zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$zipPath.sha256" -Value "$zipHash  $zipName" -Encoding ascii
    & (Join-Path $PSScriptRoot 'Test-ReleasePrivacy.ps1') -Mode Package -Path $zipPath

    if (-not $SkipInstaller) {
        $relPublish = "..\artifacts\v$Version\CloverWorkshop-win-x64"
        $relOutput = "..\artifacts\v$Version"
        $issScript = Join-Path $root 'installer\CloverWorkshop.iss'
        & $isccPath '/Q' "/DMyAppVersion=$Version" "/DMyAppFileVersion=$fileVersion" "/DPublishDir=$relPublish" "/DOutputDir=$relOutput" $issScript
        if ($LASTEXITCODE -ne 0) { throw 'Inno Setup 安装包编译失败。' }
        if (-not (Test-Path -LiteralPath $setupPath)) { throw "未生成预期安装包：$setupPath" }
        & (Join-Path $PSScriptRoot 'Test-ReleasePrivacy.ps1') -Mode Package -Path $setupPath
        $setupHash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
        Set-Content -LiteralPath "$setupPath.sha256" -Value "$setupHash  $setupName" -Encoding ascii
    }
}
finally { Pop-Location }

Write-Output "便携绿色包：$zipPath"
Write-Output "便携校验值：$zipPath.sha256"
if (-not $SkipInstaller) {
    Write-Output "Windows 安装包：$setupPath"
    Write-Output "安装包校验值：$setupPath.sha256"
}
