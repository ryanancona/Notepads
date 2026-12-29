# Continues ui-check.ps1 with the notes list, note names and themes
function FindName($name) {
  $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
  $w = Window; if ($w) { $w.FindFirst('Descendants', $c) }
}
function Click($e, [switch]$Right) { # A real click, as hover and focus matter
  if (!$e) { Note 'MISSING element to click'; return }
  if (!('Mouse' -as [type])) {
    Add-Type 'using System;using System.Runtime.InteropServices;public class Mouse{[DllImport("user32.dll")]public static extern void mouse_event(int f,int x,int y,int d,int e);}'
  }
  $r = $e.Current.BoundingRectangle
  [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int]($r.X + $r.Width / 2)), ([int]($r.Y + $r.Height / 2))
  Start-Sleep -Milliseconds 600
  if ($Right) { [Mouse]::mouse_event(8, 0, 0, 0, 0); [Mouse]::mouse_event(16, 0, 0, 0, 0) }
  else { [Mouse]::mouse_event(2, 0, 0, 0, 0); [Mouse]::mouse_event(4, 0, 0, 0, 0) }
  Start-Sleep 2
}
Click (Find 'TodayButton')
Keys 'Morning{ENTER}- Finish the homepage copy review{ENTER}- Send meeting notes before lunch' 4
$today = (Get-Date -Format 'yyyy-MM-dd') + '.txt'
Check 'Today note is saved by date' (Test-Path "$notes\$today")
Shot '4-today'
Click (Find 'NewNoteButton')
Keys 'Things to fix{ENTER}- Move the client quote higher' 4
Click (Find 'NoteTitleBox')
Keys '^a' 1; Keys 'Homepage copy review{ENTER}' 4
Check 'renames by note name' (Test-Path "$notes\Homepage copy review.txt")
Click (Find 'NoteTitleBox')
Shot '5-renamed'
Click (Find 'SearchBox'); Keys 'hosting' 2
Shot '6-search'
Check 'search finds the note' ($null -ne (FindName 'Untitled'))
Keys '^a{DEL}' 2
Click (FindName 'Homepage copy review')
$row = FindName 'Untitled (2)'
if ($row) { Click $row; Click (FindName 'Delete'); Check 'delete moves to trash' (Test-Path "$notes\Trash\Untitled (2).txt") }
Click (Find 'ThemeIndicator'); Shot '7-theme-menu'
Click (FindName 'Dark'); Start-Sleep 2
Shot '8-dark'
if ($w = Window) { try { $w.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Resize(560, 640) } catch { Note "resize: $_" } }
Start-Sleep 2; Shot '9-narrow'
Stop-App; Start-App
Shot '10-reopened-dark'
Get-ChildItem $notes -Recurse -File | ForEach-Object { Note $_.FullName.Substring($notes.Length) }
