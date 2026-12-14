Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Set-Location -LiteralPath $PSScriptRoot
Get-ChildItem -Recurse -File | Unblock-File -ErrorAction SilentlyContinue

$form = New-Object Windows.Forms.Form -Property @{ Text='BIMFinity Setup'; ClientSize='360,200'; StartPosition='CenterScreen'; FormBorderStyle='FixedDialog'; MaximizeBox=$false; Font='Segoe UI,10' }
$title = New-Object Windows.Forms.Label -Property @{ Text='BIMFinity tools for Revit'; Location='20,15'; AutoSize=$true; Font='Segoe UI,14,style=Bold' }
$label = New-Object Windows.Forms.Label -Property @{ Text='Revit version:'; Location='20,65'; AutoSize=$true }
$combo = New-Object Windows.Forms.ComboBox -Property @{ Location='140,62'; Width=190; DropDownStyle='DropDownList' }
$button = New-Object Windows.Forms.Button -Property @{ Text='Install'; Location='20,105'; Size='310,36' }
$status = New-Object Windows.Forms.Label -Property @{ Location='20,150'; Size='320,45' }
$form.Controls.AddRange(@($title, $label, $combo, $button, $status))

# Only the Revit versions that are installed here and included in this package
Get-ChildItem "$env:ProgramFiles\Autodesk" -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^Revit (\d{4})$' -and (Test-Path "$PSScriptRoot\$($_.Name.Substring(6))\SleeveCheck.dll") } |
    ForEach-Object { [void]$combo.Items.Add($_.Name.Substring(6)) }
if ($combo.Items.Count) { $combo.SelectedIndex = $combo.Items.Count - 1 }
else { $button.Enabled = $false; $status.Text = 'No supported Revit version (2023-2027) found.' }

$button.Add_Click({
    if (Get-Process Revit -ErrorAction SilentlyContinue) { $status.Text = 'Please close Revit first.'; return }
    $ver = $combo.SelectedItem
    try {
        $addins = "$env:APPDATA\Autodesk\Revit\Addins\$ver"
        New-Item "$addins\BIMFinity" -ItemType Directory -Force -ErrorAction Stop | Out-Null
        Copy-Item "$PSScriptRoot\$ver\SleeveCheck.dll" "$addins\BIMFinity" -Force -ErrorAction Stop
        Copy-Item "$PSScriptRoot\SleeveCheck.addin" $addins -Force -ErrorAction Stop
        Get-ChildItem "$addins\BIMFinity" -File | Unblock-File -ErrorAction SilentlyContinue
        $status.Text = "Done. Open Revit $ver."
    } catch {
        $status.Text = "Failed: $($_.Exception.Message)"
    }
})
[void]$form.ShowDialog()
