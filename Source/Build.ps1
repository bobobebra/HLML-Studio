$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$compiler="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

  $libHash=(Get-FileHash 0Harmony.dll).Hash
  $licenseHash=(Get-FileHash Harmony-LICENSE.txt).Hash
  "namespace HLML { internal static class Pins { public const string Library=""$libHash"",Notice=""$licenseHash""; } }" | Set-Content Source\Pins.cs -Encoding ascii
  $files=Get-ChildItem Source\*.cs | ForEach-Object FullName
  & $compiler /nologo /target:winexe /platform:x64 /optimize+ /out:HLML.exe /r:System.Web.Extensions.dll /r:0Harmony.dll /r:System.Numerics.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /resource:README.txt,Guide /resource:Source\Kestrel.hlplane,Kestrel /resource:Source\Flow.hlsl,Flow /resource:Source\Volume.hlsl,Volume /resource:Source\Post.hlsl,Post $files
  if($LASTEXITCODE){throw 'Studio compilation failed'}

