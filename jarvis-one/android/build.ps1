param([Parameter(Mandatory)][string]$OutputFile,[Parameter(Mandatory)][string]$BuildDir)
$ErrorActionPreference='Stop'
if (!(Test-Path "$env:JAVA_HOME\bin\javac.exe")) {
    $env:JAVA_HOME=(Get-ChildItem "$env:LOCALAPPDATA\Java" -Directory -Filter 'jdk-17*' | Select-Object -First 1).FullName
}
$env:Path="$env:JAVA_HOME\bin;"+$env:Path
$sdk=if($env:ANDROID_HOME){$env:ANDROID_HOME}else{"$env:LOCALAPPDATA\Android\Sdk"}
$bt="$sdk\build-tools\35.0.0"
$api="$sdk\platforms\android-35\android.jar"
$base=$PSScriptRoot
function Invoke-OmegaBuildStep($exe,[string[]]$params){
    & $exe @params
    if($LASTEXITCODE -ne 0){throw "Failed: $exe"}
}
New-Item -ItemType Directory -Force $BuildDir | Out-Null
$dir=Join-Path $BuildDir ([Guid]::NewGuid().ToString('N').Substring(0,7))
New-Item -ItemType Directory "$dir\classes","$dir\dex" -Force | Out-Null
Invoke-OmegaBuildStep "$bt\aapt2.exe" @('compile','--dir',"$base\res",'-o',"$dir\resources.zip")
Invoke-OmegaBuildStep "$bt\aapt2.exe" @('link','-I',$api,'-A',"$base\assets",'--manifest',"$base\AndroidManifest.xml",'-o',"$dir\base.apk","$dir\resources.zip")
Invoke-OmegaBuildStep 'javac.exe' @('-encoding','UTF-8','-source','8','-target','8','-bootclasspath',"$api;$bt\core-lambda-stubs.jar" ,'-d',"$dir\classes","$base\src\Main.java","$base\src\QuickMath.java","$base\src\VoiceShape.java","$base\src\LongMic.java")
Invoke-OmegaBuildStep 'jar.exe' @('cf',"$dir\classes.jar",'-C',"$dir\classes",'.')
Invoke-OmegaBuildStep 'java.exe' @('-Xmx512m','-cp',"$bt\lib\d8.jar",'com.android.tools.r8.D8','--min-api','26','--lib',$api,'--output',"$dir\dex","$dir\classes.jar")
Invoke-OmegaBuildStep 'jar.exe' @('uf',"$dir\base.apk",'-C',"$dir\dex",'classes.dex')
Invoke-OmegaBuildStep "$bt\zipalign.exe" @('-f','4',"$dir\base.apk","$dir\aligned.apk")
$keys="$env:LOCALAPPDATA\JarvisOmega\Signing"
New-Item -ItemType Directory -Force $keys | Out-Null
$store="$keys\mobile-release.p12"
$secret="$keys\mobile-release.dpapi"
if(!(Test-Path $store) -and !(Test-Path $secret)){
    $pw=[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(36))
    ConvertFrom-SecureString (ConvertTo-SecureString $pw -AsPlainText -Force) | Set-Content -LiteralPath $secret
}
$env:OMEGA_BUILD_PASS=ConvertFrom-SecureString (ConvertTo-SecureString (Get-Content $secret)) -AsPlainText
try {
    if(!(Test-Path $store)){
        Invoke-OmegaBuildStep 'keytool.exe' @('-genkeypair','-keystore',$store,'-storepass:env','OMEGA_BUILD_PASS','-keypass:env','OMEGA_BUILD_PASS','-alias','omega','-keyalg','RSA','-keysize','3072','-validity','10000','-dname','CN=Omega Private Mobile')
    }
    $signer="$bt\lib\apksigner.jar"
    Invoke-OmegaBuildStep 'java.exe' @('-jar',$signer,'sign','--ks',$store,'--ks-pass','env:OMEGA_BUILD_PASS','--v4-signing-enabled','false','--out',$OutputFile,"$dir\aligned.apk")
    Invoke-OmegaBuildStep 'java.exe' @('-jar',$signer,'verify','--verbose','--print-certs',$OutputFile)
    & "$bt\aapt.exe" dump badging $OutputFile | Select-Object -First 7
}finally{Remove-Item Env:OMEGA_BUILD_PASS -ErrorAction SilentlyContinue}
