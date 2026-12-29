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
  else { [Mouse]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 120; [Mouse]::mouse_event(4, 0, 0, 0, 0) }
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
function Row($name) { # The notes list button, not the tab of the same name
  $c = New-Object System.Windows.Automation.AndCondition (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name),
    (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Button))
  (Window).FindFirst('Descendants', $c)
}
Click (Row 'Homepage copy review')
Click (FindName 'Pin'); Shot '6b-pinned'
Check 'pins' ($null -ne (FindName 'PINNED'))
$row = Row 'Untitled (2)'
if ($row) { Click $row; Shot '6c-row'; Click (FindName 'Delete'); Shot '6d-trash'; Check 'delete moves to trash' (Test-Path "$notes\Trash\Untitled (2).txt") }
Click (Row 'Restore')
Check 'restore from trash' (Test-Path "$notes\Untitled (2).txt")
function Theme { (Find 'ThemeIndicator').Current.Name }
Click (Find 'MainMenuButton'); Shot '7a-main-menu'
$tabs = { (Window).FindAll('Descendants', (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::ListItem))).Count }
$before = & $tabs
Click (Find 'MenuCreateNewButton')
Note "Tabs $before -> $(& $tabs)"
Check 'main menu works by mouse' ((& $tabs) -gt $before)
Keys '{ESC}'
Click (Find 'ThemeIndicator'); Shot '7-theme-menu'
Keys '{UP}'; Keys '{UP}'; Shot '7b-arrow-keys'
Note "Focused: $([System.Windows.Automation.AutomationElement]::FocusedElement.Current.Name)"
Keys '{ENTER}' 2
Note "Theme after Enter: $(Theme)"
Keys '{ESC}'
if ((Theme) -ne 'Dark') {
  Click (Find 'ThemeIndicator')
  try { (FindName 'Dark').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle() } catch { Note "Toggle: $_" }
  Start-Sleep 2; Shot '7c-toggle'
  Note "Theme after toggle: $(Theme)"
  Keys '{ESC}'
}
if ((Theme) -ne 'Dark') { # The settings pane does the same thing without a menu
  Keys '{F1}' 3; Shot '7d-settings'
  Click (FindName 'Personalization'); Shot '7e-personalization'
  Click (Find 'ThemeModeDarkButton'); Keys '{F1}' 2
  Note "Theme after settings: $(Theme)"
}
Check 'dark mode' ((Theme) -eq 'Dark')
Shot '8-dark'
if ($w = Window) { try { $w.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Resize(560, 640) } catch { Note "resize: $_" } }
Start-Sleep 2; Shot '9-narrow'
Stop-App; Start-App
Shot '10-reopened-dark'
Get-ChildItem $notes -Recurse -File | ForEach-Object { Note $_.FullName.Substring($notes.Length) }
