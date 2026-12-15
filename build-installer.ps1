# DeskPet 빌드 + 설치 프로그램 생성 → releases\DeskPet-Setup.exe
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$ver = (Get-Content VERSION).Trim()
$stage = 'releases\stage'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null

& $csc /nologo /optimize+ /codepage:65001 /target:winexe /win32icon:installer\DeskPet.ico /resource:installer\DeskPet.ico,DeskPet.ico "/out:$stage\DeskPet.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Program.cs
if ($LASTEXITCODE) { throw 'DeskPet 빌드 실패' }
Copy-Item sprites "$stage\sprites" -Recurse
Set-Content "$stage\sprites\.ver" $ver -NoNewline   # 업데이터가 이미지 버전을 알아보는 표식

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = 'releases\payload.zip'
Remove-Item $zip -ErrorAction SilentlyContinue
[IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $stage), (Join-Path (Resolve-Path releases) 'payload.zip'), 'Optimal', $false)
Set-Content releases\version.txt $ver -NoNewline

& $csc /nologo /optimize+ /codepage:65001 /target:winexe /win32icon:installer\DeskPet.ico /out:releases\DeskPet-Setup.exe `
  /r:System.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
  /resource:releases\payload.zip,payload.zip /resource:releases\version.txt,version.txt installer\Setup.cs
if ($LASTEXITCODE) { throw '설치 프로그램 빌드 실패' }
Copy-Item "$stage\DeskPet.exe" releases\DeskPet.exe -Force
Copy-Item releases\payload.zip releases\DeskPet.zip -Force   # 릴리즈용: exe + sprites
"완료: releases\DeskPet-Setup.exe ($ver)"
