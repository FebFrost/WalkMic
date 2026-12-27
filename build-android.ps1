param([Parameter(Mandatory)][string]$Sdk,[Parameter(Mandatory)][string]$Keystore,[Parameter(Mandatory)][string]$PasswordFile)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$bt=Join-Path $Sdk 'build-tools/34.0.0'
$jar=Join-Path $Sdk 'platforms/android-34/android.jar'
if(!(Test-Path $bt)){$bt=Join-Path $Sdk 'android-14';$jar=Join-Path $Sdk 'android-34/android.jar'}
$src=Join-Path $PSScriptRoot android
$d=Join-Path $PSScriptRoot "build/android-$([guid]::NewGuid())"
New-Item -ItemType Directory -Force "$d/classes","$d/dex" | Out-Null
& "$bt/aapt.exe" package -f -m -J $d -S "$src/res" -M "$src/AndroidManifest.xml" -I $jar -F "$d/unsigned.apk"
$files=(Get-ChildItem $src -Filter *.java).FullName
javac -encoding UTF-8 -source 8 -target 8 -cp $jar -d "$d/classes" $files "$d/app/walkmic/mobile/R.java"
jar cf "$d/app.jar" -C "$d/classes" .
java -cp "$bt/lib/d8.jar" com.android.tools.r8.D8 --min-api 26 --lib $jar --output "$d/dex" "$d/app.jar"
Push-Location "$d/dex"
try {& "$bt/aapt.exe" add ../unsigned.apk classes.dex} finally {Pop-Location}
& "$bt/zipalign.exe" -f 4 "$d/unsigned.apk" "$d/aligned.apk"
java -jar "$bt/lib/apksigner.jar" sign --ks $Keystore --ks-pass "file:$PasswordFile" --v4-signing-enabled false --out "$PSScriptRoot/build/WalkMic.apk" "$d/aligned.apk"
java -jar "$bt/lib/apksigner.jar" verify --print-certs "$PSScriptRoot/build/WalkMic.apk"
