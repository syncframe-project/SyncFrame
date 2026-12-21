# SyncFrame Native Launcher Compiler - Builds SyncFrame.exe with embedded SyncFrame.ico (Zero external tools!)
param(
    [string]$AppDir  = (Split-Path $PSScriptRoot -Parent),
    [string]$OutExe  = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) "SyncFrame.exe")
)

$ErrorActionPreference = "Stop"
$icoPath = Join-Path $AppDir "assets\SyncFrame.ico"
$cscCandidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw "Built-in .NET csc.exe compiler not found on this Windows machine." }

$csSrc = @'
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("SyncFrame")]
[assembly: AssemblyProduct("SyncFrame")]
[assembly: AssemblyDescription("Zero-Footprint Android to Windows Companion Suite")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class SyncFrameLauncher {
    [STAThread]
    static void Main() {
        try {
            string rootDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string appDir  = Path.Combine(rootDir, "app");
            string batFile = Path.Combine(appDir, "SyncFrame.bat");
            if (!File.Exists(batFile)) {
                appDir  = rootDir;
                batFile = Path.Combine(rootDir, "SyncFrame.bat");
            }
            if (!File.Exists(batFile)) {
                MessageBox.Show("SyncFrame.bat was not found in app\\ or current folder.", "SyncFrame", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string psDir = appDir.Replace("'", "''");
            string psBat = batFile.Replace("'", "''");
            string psCmd =
                "try { $global:BaseDir='" + psDir + "'; $global:ScriptFile='" + psBat + "'; " +
                "$c=[IO.File]::ReadAllText('" + psBat + "',[Text.Encoding]::UTF8); " +
                "$m='#---'+'PS---'; Invoke-Expression $c.Substring($c.IndexOf($m)) } " +
                "catch { try { [IO.File]::AppendAllText((Join-Path '" + psDir + "' 'syncframe_error.log'), " +
                "('['+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')+'] [ERR] [Startup] '+$_.Exception.Message+[Environment]::NewLine), [Text.Encoding]::UTF8) } catch {}; " +
                "Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'SyncFrame Startup Error', 0, 16) | Out-Null }";

            var psi = new ProcessStartInfo {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + psCmd + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = appDir
            };
            Process.Start(psi);
        } catch (Exception ex) {
            MessageBox.Show(ex.Message, "SyncFrame Launcher Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
'@

$tmpCs = Join-Path $env:TEMP ("SyncFrameLauncher_" + [Guid]::NewGuid().ToString("N") + ".cs")
try {
    [IO.File]::WriteAllText($tmpCs, $csSrc, [Text.Encoding]::UTF8)
    $argsList = @("/nologo", "/target:winexe", "/optimize+", "/out:$OutExe", "/r:System.Windows.Forms.dll")
    if (Test-Path $icoPath) { $argsList += "/win32icon:$icoPath" }
    $argsList += $tmpCs
    & $csc @argsList
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $OutExe)) { throw "csc.exe failed with exit code $LASTEXITCODE" }
    $sz = (Get-Item $OutExe).Length
    Write-Host "[OK] Built native launcher: $OutExe ($sz bytes, icon embedded, zero-CMD)" -ForegroundColor Green
} finally {
    if (Test-Path $tmpCs) { Remove-Item $tmpCs -Force -ErrorAction SilentlyContinue }
}
