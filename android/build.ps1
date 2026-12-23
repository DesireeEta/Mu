param(
    [string]$Sdk = $env:ANDROID_HOME, [string]$Ndk = $env:ANDROID_NDK_HOME,
    [string]$Jdk = $env:JAVA_HOME, [string]$BuildTools = '34.0.0',
    [string]$Platform = 'android-35', [switch]$NativeOnly, [switch]$DeviceTest
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot
$out = "$root/.build/android"
$deps = "$out/deps"
$env:JAVA_HOME = $Jdk
$tools = "$Sdk/build-tools/$BuildTools"
$android = "$Sdk/platforms/$Platform/android.jar"
$llvm = "$Ndk/toolchains/llvm/prebuilt/windows-x86_64/bin"
function Run-Checked([string]$exe) {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "$exe failed ($LASTEXITCODE)" }
}
function Get-Dependency($url,$hash) {
    $file = "$deps/$(Split-Path -Leaf $url)"
    if (!(Test-Path $file)) { Invoke-WebRequest $url -OutFile $file }
    if ((Get-FileHash $file).Hash -ne $hash) { throw "Invalid SHA-256 for $file" }
    return $file
}
New-Item -Type Directory -Force $deps | Out-Null
$src = Get-Dependency 'https://ffmpeg.org/releases/ffmpeg-8.0.1.tar.xz' '05EE0B03119B45C0BDB4DF654B96802E909E0A752F72E4FE3794F487229E5A41'
$inc = "$deps/ffmpeg-8.0.1"
if (!(Test-Path "$inc/COPYING.LGPLv2.1")) { Run-Checked tar -xf $src -C $deps }
Set-Content -Encoding ascii "$inc/libavutil/avconfig.h" @('#define AV_HAVE_BIGENDIAN 0','#define AV_HAVE_FAST_UNALIGNED 1')
$stage = "$out/stage-$([guid]::NewGuid().ToString('N').Substring(0,8))"
New-Item -Type Directory -Force "$stage/assets","$stage/classes","$stage/res/drawable-nodpi" | Out-Null
foreach ($abi in @('arm64-v8a','x86_64')) {
    $arm = $abi -eq 'arm64-v8a'
    $arch = if ($arm) {'arm64'} else {'x86_64'}
    $target = if ($arm) {'aarch64'} else {'x86_64'}
    $hash = if ($arm) {'7ED438D3849FD29BD5FC70EE4A0D44980FA7FBEEDB751D63FB53ED3CBD94A7AB'} else {'01EDEE12184EAE5E0E0CE8A8D8C65EEDBF921E190E593F7E18C06EC3DC7B3535'}
    $v = '8.0.1-1.5.13'
    $jar = Get-Dependency "https://repo.maven.apache.org/maven2/org/bytedeco/ffmpeg/$v/ffmpeg-$v-android-$arch.jar" $hash
    $lib = "$stage/lib/$abi"
    Run-Checked tar -xf $jar -C $stage "lib/$abi/libavcodec.so" "lib/$abi/libavformat.so" "lib/$abi/libavutil.so" "lib/$abi/libswresample.so"
    Run-Checked "$llvm/clang.exe" "--target=$target-linux-android28" -shared -O2 -fPIC -Wall "-I$inc" "$PSScriptRoot/native/decode.c" "-L$lib" -lavformat -lavcodec -lswresample -lavutil '-Wl,-z,max-page-size=16384' '-Wl,--no-undefined' -o "$lib/libmu.so"
}
if ($NativeOnly) {return}
Copy-Item "$PSScriptRoot/res/*" -Recurse -Destination "$stage/res" -Force
Copy-Item "$PSScriptRoot/ui/*" -Destination "$stage/assets"
Copy-Item "$root/src/Locales/*.json" -Destination "$stage/assets"
Get-Content "$inc/COPYING.LGPLv3","$inc/COPYING.GPLv3" | Set-Content -Encoding utf8 "$stage/assets/lgpl.txt"
$icon = [IO.File]::ReadAllBytes("$root/src/Assets/app.ico")
$offset = [BitConverter]::ToInt32($icon,18)
if ($icon[$offset] -ne 137) {throw 'Expected PNG icon'}
[IO.File]::WriteAllBytes("$stage/res/drawable-nodpi/icon.png",$icon[$offset..($icon.Length-1)])
Copy-Item "$stage/res/drawable-nodpi/icon.png" "$stage/assets/icon.png"
Push-Location $stage
try {
Run-Checked "$tools/aapt2.exe" compile --dir res -o res.zip
$manifest = Get-Content "$PSScriptRoot/AndroidManifest.xml" -Raw
$rename = @()
if ($DeviceTest) {
    $manifest = $manifest.Replace('</manifest>', '<instrumentation android:name="io.github.desireeeta.mu.Probe" android:targetPackage="io.github.desireeeta.mu.checks"/></manifest>')
    $manifest = $manifest.Replace('android:label="μ"', 'android:label="μ Test"')
    $manifest = $manifest.Replace('</application>', '<provider android:name="io.github.desireeeta.mu.Probe$Docs" android:authorities="io.github.desireeeta.mu.checks.docs" android:exported="true" android:grantUriPermissions="true" android:permission="android.permission.MANAGE_DOCUMENTS"/></application>')
    $rename = @('--rename-manifest-package','io.github.desireeeta.mu.checks')
    foreach ($ext in 'mp3','flac','wav','aiff','m4a','wma') {
        Copy-Item "$deps/tone.$ext" assets
    }
}
Set-Content -Encoding utf8 manifest.xml $manifest
Run-Checked "$tools/aapt2.exe" link -I $android --manifest manifest.xml -A assets --java gen -o raw.apk @rename res.zip
} finally { Pop-Location }
$files = (Get-ChildItem "$PSScriptRoot/java","$stage/gen" -Recurse -Filter '*.java').FullName
if ($DeviceTest) { $files += "$PSScriptRoot/tests/Probe.java" }
Run-Checked "$Jdk/bin/javac.exe" -encoding UTF-8 -source 8 -target 8 -bootclasspath "$android;$tools/core-lambda-stubs.jar" -d "$stage/classes" @files
Run-Checked "$Jdk/bin/jar.exe" cf "$stage/classes.jar" -C "$stage/classes" .
Run-Checked "$Jdk/bin/java.exe" -cp "$tools/lib/d8.jar" com.android.tools.r8.D8 --lib $android --min-api 28 --output $stage "$stage/classes.jar"
Run-Checked "$Jdk/bin/jar.exe" uf "$stage/raw.apk" -C $stage classes.dex -C $stage lib
Push-Location $stage
try { Run-Checked "$tools/zipalign.exe" -f 4 raw.apk aligned.apk } finally { Pop-Location }
$key = "$out/local-test.jks"
if (!(Test-Path $key)) {
    Run-Checked "$Jdk/bin/keytool.exe" -genkeypair -alias mu -keystore $key -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=Mu Android Local Test' -storepass android -keypass android
}
$apk = if ($DeviceTest) {"$out/probe.apk"} else {"$root/Mu-Android-1.0-test.apk"}
Run-Checked "$Jdk/bin/java.exe" -jar "$tools/lib/apksigner.jar" sign --ks $key --ks-pass pass:android --out $apk "$stage/aligned.apk"
Run-Checked "$Jdk/bin/java.exe" -jar "$tools/lib/apksigner.jar" verify --verbose $apk
Write-Output $apk
