<#
.SYNOPSIS
  Build PlayroomNative.exe (the settings launcher, Source\launcher\PlayroomNative.cs) into the repository folder.

.DESCRIPTION
  Uses the C# compiler that ships with Windows (.NET Framework 4.x, csc.exe): nothing has to be installed, and the
  program runs on any Windows 10/11.
#>
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$Csc = Join-Path $Fw 'csc.exe'
if (-not (Test-Path $Csc)) { throw ".NET Framework 4 compiler not found: $Csc" }
$out = Join-Path $Root 'PlayroomNative.exe'
$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll' | ForEach-Object { "/reference:$(Join-Path $Fw $_)" }
& $Csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /codepage:65001 "/out:$out" @refs (Get-ChildItem (Join-Path $Root 'Source\launcher\*.cs') | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "csc failed (exit $LASTEXITCODE)" }
"built: $out"
