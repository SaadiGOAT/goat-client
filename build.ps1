[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$out=Join-Path $root 'out'
[IO.Directory]::CreateDirectory($out)|Out-Null
foreach($name in @('fabric-1.21.11.json','windows-x64.json')){
  $plan=Join-Path (Join-Path $root 'preflight') $name
  $null=Get-Content -Raw -LiteralPath $plan | ConvertFrom-Json
}
$plans=Join-Path $out 'preflight'
[IO.Directory]::CreateDirectory($plans)|Out-Null
foreach($name in @('fabric-1.21.11.json','windows-x64.json')){
  [IO.File]::Copy((Join-Path $root "preflight\$name"),(Join-Path $plans $name),$true)
}
$pack=Join-Path $out 'GOAT-1.21.11.mrpack'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stream=[IO.File]::Open($pack,[IO.FileMode]::Create)
try {
  $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
  try {
    $item=$zip.CreateEntry('modrinth.index.json')
    $item.LastWriteTime=[DateTimeOffset]::Parse('2026-01-01T00:00:00Z',[Globalization.CultureInfo]::InvariantCulture)
    $target=$item.Open()
    try {$raw=[IO.File]::ReadAllBytes((Join-Path $root 'modrinth.index.json'));$target.Write($raw,0,$raw.Length)}
    finally {$target.Dispose()}
  } finally {$zip.Dispose()}
} finally {$stream.Dispose()}
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(-not (Test-Path -LiteralPath $csc -PathType Leaf)){throw ' .NET Framework 4.x x64 compiler not found.'}
$binary=Join-Path $out 'GOAT-Client.exe'
$src=Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName
& $csc /nologo /target:winexe /platform:x64 /optimize+ "/out:$binary" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Net.Http.dll $src
if($LASTEXITCODE -ne 0){throw "GOAT compilation failed: $LASTEXITCODE"}
"Built $binary (unsigned)"

