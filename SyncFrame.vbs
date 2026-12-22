Option Explicit
Dim fso, sh, rootDir, appDir, batFile, psDir, psBat, cmd
Set fso = CreateObject("Scripting.FileSystemObject")
Set sh  = CreateObject("WScript.Shell")

rootDir = fso.GetParentFolderName(WScript.ScriptFullName)
appDir  = fso.BuildPath(rootDir, "app")
batFile = fso.BuildPath(appDir, "SyncFrame.bat")

If Not fso.FileExists(batFile) Then
    appDir  = rootDir
    batFile = fso.BuildPath(rootDir, "SyncFrame.bat")
End If

If Not fso.FileExists(batFile) Then
    MsgBox "SyncFrame.bat was not found inside app\ or the current folder!", 16, "SyncFrame"
    WScript.Quit 1
End If

psDir = Replace(appDir, "'", "''")
psBat = Replace(batFile, "'", "''")

cmd = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -Command " & Chr(34) & _
      "try { $global:BaseDir='" & psDir & "'; $global:ScriptFile='" & psBat & "'; " & _
      "$c=[IO.File]::ReadAllText('" & psBat & "',[Text.Encoding]::UTF8); " & _
      "$m='#---'+'PS---'; Invoke-Expression $c.Substring($c.IndexOf($m)) } " & _
      "catch { try { [IO.File]::AppendAllText((Join-Path '" & psDir & "' 'syncframe_error.log'), " & _
      "('['+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')+'] [ERR] [Startup] '+$_.Exception.Message+[Environment]::NewLine), [Text.Encoding]::UTF8) } catch {}; " & _
      "Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'SyncFrame Startup Error', 0, 16) | Out-Null }" & Chr(34)

' WindowStyle 0 = SW_HIDE (Zero CMD / Console window flash)
sh.Run cmd, 0, False
