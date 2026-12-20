' Launches Install-BigIcons.ps1 without a console window - made by MrJoelPt
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
cmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File """ & here & "\Install-BigIcons.ps1"""
CreateObject("WScript.Shell").Run cmd, 0, False
