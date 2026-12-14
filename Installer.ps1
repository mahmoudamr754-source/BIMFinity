Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Set-Location -LiteralPath $PSScriptRoot

$form = New-Object Windows.Forms.Form -Property @{ Text='BIMFinity Setup v1.4'; ClientSize='360,200'; StartPosition='CenterScreen'; FormBorderStyle='FixedDialog'; MaximizeBox=$false; Font='Segoe UI,10' }
$title = New-Object Windows.Forms.Label -Property @{ Text='BIMFinity - Sleeve Check'; Location='20,15'; AutoSize=$true; Font='Segoe UI,14,style=Bold' }
$label = New-Object Windows.Forms.Label -Property @{ Text='Revit version:'; Location='20,65'; AutoSize=$true }
$combo = New-Object Windows.Forms.ComboBox -Property @{ Location='140,62'; Width=190; DropDownStyle='DropDownList' }
$button = New-Object Windows.Forms.Button -Property @{ Text='Install'; Location='20,105'; Size='310,36' }
$status = New-Object Windows.Forms.Label -Property @{ Location='20,150'; Size='320,45' }
$form.Controls.AddRange(@($title, $label, $combo, $button, $status))

# List the Revit versions installed on this PC
Get-ChildItem "$env:ProgramFiles\Autodesk" -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^Revit (\d{4})$' -and (Test-Path "$($_.FullName)\RevitAPI.dll") } |
    ForEach-Object { [void]$combo.Items.Add($_.Name.Substring(6)) }
if ($combo.Items.Count) { $combo.SelectedIndex = $combo.Items.Count - 1 }
else { $button.Enabled = $false; $status.Text = 'No Revit installation found.' }

$button.Add_Click({
    if (Get-Process Revit -ErrorAction SilentlyContinue) { $status.Text = 'Please close Revit first.'; return }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { $status.Text = '.NET 10 SDK is not installed.'; return }
    $ver = $combo.SelectedItem
    $button.Enabled = $false
    $status.Text = 'Installing, please wait...'
    $form.Refresh()
    try {
        Remove-Item obj, out -Recurse -Force -ErrorAction SilentlyContinue
        $log = & dotnet build SleeveCheck.csproj -c Release "-p:RevitVersion=$ver" -o out 2>&1
        $log | Out-File install_log.txt
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
        $addins = "$env:APPDATA\Autodesk\Revit\Addins\$ver"
        New-Item "$addins\BIMFinity" -ItemType Directory -Force -ErrorAction Stop | Out-Null
        Copy-Item out\SleeveCheck.dll "$addins\BIMFinity" -Force -ErrorAction Stop
        Copy-Item SleeveCheck.addin $addins -Force -ErrorAction Stop
        $status.Text = "Done. Open Revit $ver."
    } catch {
        $status.Text = "Failed: $($_.Exception.Message) See install_log.txt"
    }
    $button.Enabled = $true
})
[void]$form.ShowDialog()
