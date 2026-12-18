param([string]$Output = (Join-Path $PSScriptRoot 'Aigis.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x x64 compiler not found.' }
$Output = [System.IO.Path]::GetFullPath($Output)
Push-Location $PSScriptRoot
try {
  & $compiler /nologo /optimize+ /target:winexe /platform:x64 /langversion:5 ('/out:'+ $Output) /win32manifest:app.manifest /win32icon:assets/Aigis.ico /resource:assets/aigis.png,Aigis.Sprite /resource:assets/Aigis.ico,Aigis.Icon /r:System.Windows.Forms.dll /r:System.Drawing.dll Program.cs
  if ($LASTEXITCODE -ne 0) { throw ('Compilation failed (exit ' + $LASTEXITCODE + ').') }
  Write-Output $Output
} finally { Pop-Location }
