# A picture of the whole screen, for the tests on GitHub.
param([string]$To)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$picture = [System.Drawing.Bitmap]::new($area.Width, $area.Height)
$drawing = [System.Drawing.Graphics]::FromImage($picture)
$drawing.CopyFromScreen($area.Location, [System.Drawing.Point]::Empty, $area.Size)
$picture.Save([IO.Path]::GetFullPath($To, (Get-Location).Path))
