# Builds Ball-Kick WebGL demo into ./Builds/WebGL (gitignored).
# Run from repo root: powershell -ExecutionPolicy Bypass -File scripts/build_webgl.ps1
# Requires Unity 6000.7.1f1 with WebGLSupport installed.

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$UnityProj = Join-Path $RepoRoot "unity"
$OutDir = Join-Path $RepoRoot "Builds\WebGL"
$LogFile = Join-Path $RepoRoot "Builds\webgl-build.log"

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Write-Host "[build_webgl] Building WebGL Staging Demo -> $OutDir"

$UnityCli = $null
if ($env:LOCALAPPDATA) {
    $UnityCli = Join-Path $env:LOCALAPPDATA "Unity/bin/unity.exe"
}
if (-not $UnityCli -or -not (Test-Path $UnityCli)) {
    $cmd = Get-Command unity -ErrorAction SilentlyContinue
    if ($cmd) { $UnityCli = $cmd.Source }
}

if ($UnityCli -and (Test-Path $UnityCli)) {
    & $UnityCli build $UnityProj --target WebGL --execute-method BallKick.Editor.WebGLBuilder.BuildWebGLDemo --no-tail --log-file $LogFile
    $code = $LASTEXITCODE
} else {
    $UnityExe = $env:UNITY_EDITOR_PATH
    if (-not $UnityExe) {
        $progFiles = if ($env:ProgramFiles) { $env:ProgramFiles } else { "/Applications" }
        $candidates = @(
            (Join-Path $progFiles "Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe"),
            "/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity"
        )
        foreach ($c in $candidates) {
            if (Test-Path $c) { $UnityExe = $c; break }
        }
    }
    if (-not $UnityExe -or -not (Test-Path $UnityExe)) {
        throw "Neither unity CLI nor Unity Editor found. Set UNITY_EDITOR_PATH."
    }
    $proc = Start-Process -FilePath $UnityExe -ArgumentList @("-batchmode", "-quit", "-projectPath", "`"$UnityProj`"", "-buildTarget", "WebGL", "-executeMethod", "BallKick.Editor.WebGLBuilder.BuildWebGLDemo", "-logFile", "`"$LogFile`"") -Wait -PassThru
    $code = $proc.ExitCode
}

if ($code -ne 0) {
    if (Test-Path $LogFile) { Get-Content $LogFile -Tail 60 }
    throw "WebGL build failed with exit code $code"
}
Write-Host "[build_webgl] OK! Output ready at $OutDir"
node (Join-Path $PSScriptRoot "prepare_cf_pages.mjs")
if ($LASTEXITCODE -ne 0) {
    throw "Cloudflare Pages packaging failed with exit code $LASTEXITCODE"
}
Write-Host "[build_webgl] Deploy Staging (Preview): npx wrangler pages deploy Builds/WebGL-cf --project-name ball-kick-web --branch staging  (https://staging.ball-kick-web.pages.dev)"
Write-Host "[build_webgl] Deploy Production (main):   npx wrangler pages deploy Builds/WebGL-cf --project-name ball-kick-web --branch main     (https://ball-kick-web.pages.dev)"
