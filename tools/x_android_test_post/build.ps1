# X Test Post APK を Unity 付属の Android SDK でビルドする
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Sdk = "C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK"
$Jdk = "C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK"
$BuildTools = Join-Path $Sdk "build-tools\36.0.0"
$AndroidJar = Join-Path $Sdk "platforms\android-34\android.jar"
$App = Join-Path $Root "app\src\main"
$Out = Join-Path $Root "build"
$Dist = Join-Path $Root "dist"

$env:JAVA_HOME = $Jdk
$env:Path = "$Jdk\bin;" + $env:Path

foreach ($name in @("compiled", "gen", "obj", "dex", "app-unsigned.apk", "app-with-dex.apk", "app-aligned.apk")) {
    $target = Join-Path $Out $name
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $Out, $Dist, (Join-Path $Out "compiled"), (Join-Path $Out "gen"), (Join-Path $Out "obj"), (Join-Path $Out "dex") | Out-Null

& "$BuildTools\aapt2.exe" compile --dir (Join-Path $App "res") -o (Join-Path $Out "compiled")
if ($LASTEXITCODE -ne 0) { throw "aapt2 compile failed" }

$flat = Get-ChildItem (Join-Path $Out "compiled") -Filter "*.flat" | ForEach-Object { $_.FullName }
& "$BuildTools\aapt2.exe" link `
    -o (Join-Path $Out "app-unsigned.apk") `
    -I $AndroidJar `
    --manifest (Join-Path $App "AndroidManifest.xml") `
    --java (Join-Path $Out "gen") `
    --min-sdk-version 26 `
    --target-sdk-version 34 `
    --auto-add-overlay `
    $flat
if ($LASTEXITCODE -ne 0) { throw "aapt2 link failed" }

$javaFiles = @()
$javaFiles += Get-ChildItem (Join-Path $App "java") -Recurse -Filter "*.java" | ForEach-Object { $_.FullName }
$javaFiles += Get-ChildItem (Join-Path $Out "gen") -Recurse -Filter "*.java" | ForEach-Object { $_.FullName }

& "$Jdk\bin\javac.exe" -encoding UTF-8 -source 8 -target 8 -bootclasspath $AndroidJar -d (Join-Path $Out "obj") $javaFiles
if ($LASTEXITCODE -ne 0) { throw "javac failed" }

$classFiles = Get-ChildItem (Join-Path $Out "obj") -Recurse -Filter "*.class" | ForEach-Object { $_.FullName }
& "$BuildTools\d8.bat" --lib $AndroidJar --min-api 26 --output (Join-Path $Out "dex") $classFiles
if ($LASTEXITCODE -ne 0) { throw "d8 failed" }

Copy-Item (Join-Path $Out "app-unsigned.apk") (Join-Path $Out "app-with-dex.apk") -Force
Push-Location (Join-Path $Out "dex")
& "$Jdk\bin\jar.exe" uf (Join-Path $Out "app-with-dex.apk") classes.dex
Pop-Location

& "$BuildTools\zipalign.exe" -f 4 (Join-Path $Out "app-with-dex.apk") (Join-Path $Out "app-aligned.apk")
if ($LASTEXITCODE -ne 0) { throw "zipalign failed" }

$Keystore = Join-Path $Root "debug.keystore"
if (-not (Test-Path $Keystore)) {
    & "$Jdk\bin\keytool.exe" -genkeypair -v `
        -keystore $Keystore `
        -storepass android `
        -alias androiddebugkey `
        -keypass android `
        -keyalg RSA `
        -keysize 2048 `
        -validity 10000 `
        -dname "CN=XTestPost,O=GcgOnline,C=JP"
}

$Apk = Join-Path $Dist "XTestPost.apk"
& "$BuildTools\apksigner.bat" sign `
    --ks $Keystore `
    --ks-pass pass:android `
    --key-pass pass:android `
    --ks-key-alias androiddebugkey `
    --out $Apk `
    (Join-Path $Out "app-aligned.apk")
if ($LASTEXITCODE -ne 0) { throw "apksigner failed" }

Write-Host "APK: $Apk"
