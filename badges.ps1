# Adlany's Look - app badges on thumbnails
# Puts the icon of the app that opens a file (Ps, Ai, Id, Photos, VLC...)
# in the corner of its thumbnail in File Explorer, like Windows does for .ai.
#   badges.ps1            -> add the badges
#   badges.ps1 -Uninstall -> put everything back as it was
param([switch]$Uninstall)

$ErrorActionPreference = 'SilentlyContinue'

$exts = @(
  # design
  '.psd','.psb','.ai','.eps','.indd','.idml','.pdf','.svg','.svgz','.tga','.aep','.prproj','.xd','.fig','.cdr',
  # pictures
  '.jpg','.jpeg','.jfif','.png','.gif','.bmp','.webp','.heic','.tif','.tiff','.ico','.raw','.cr2','.nef','.arw','.dng',
  # video
  '.mp4','.mov','.avi','.mkv','.wmv','.webm','.m4v','.mpg','.mpeg','.3gp',
  # music
  '.mp3','.m4a','.wav','.flac','.aac','.ogg',
  # office
  '.docx','.doc','.xlsx','.xls','.pptx','.ppt'
)

# these get their badge drawn by Adlany's Look itself (Windows' own badge is turned off for them,
# so there are never two badges). The rest get the badge from Windows.
$drawn = @('.psd','.psb','.ai','.eps','.indd','.pdf','.svg','.svgz','.tga',
  '.jpg','.jpeg','.jfif','.jpe','.png','.gif','.bmp','.dib','.tif','.tiff')
$exts = $drawn + ($exts | Where-Object { $drawn -notcontains $_ })

$cu = [Microsoft.Win32.Registry]::CurrentUser
$lm = [Microsoft.Win32.Registry]::LocalMachine
$cr = [Microsoft.Win32.Registry]::ClassesRoot
$backupPath = 'Software\AdlanysLook\Badges'

function Read-Value($root, $path, $name) {
  $k = $root.OpenSubKey($path)
  if ($k -eq $null) { return $null }
  $v = $k.GetValue($name)
  $k.Close()
  return $v
}

# the "type" Windows uses for this extension (the app the user chose comes first)
function Get-ProgId($ext) {
  $p = Read-Value $cu "Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\$ext\UserChoice" 'ProgId'
  if ($p) { return $p }
  $p = Read-Value $cr $ext ''
  if ($p) { return $p }
  return $null
}

# the icon of that app
function Get-Icon($progId) {
  $v = Read-Value $cr "$progId\DefaultIcon" ''
  if ($v -and $v -notmatch '%1') { return [Environment]::ExpandEnvironmentVariables($v) }
  $v = Read-Value $cr "$progId\Application" 'ApplicationIcon'
  if ($v) { return $v }
  $v = Read-Value $cr "$progId\shell\open\command" ''
  if ($v) {
    $v = [Environment]::ExpandEnvironmentVariables($v)
    if ($v.StartsWith('"')) { $exe = $v.Substring(1, $v.IndexOf('"', 1) - 1) }
    else { $exe = ($v -split '\s+')[0] }
    if ($exe -and (Test-Path $exe)) { return "$exe,0" }
  }
  return $null
}

if ($Uninstall) {
  $bk = $cu.OpenSubKey($backupPath)
  if ($bk -ne $null) {
    foreach ($p in $bk.GetValueNames()) {
      $old = [string]$bk.GetValue($p)
      $path = "Software\Classes\$p"
      $k = $cu.OpenSubKey($path, $true)
      if ($k -eq $null) { continue }
      if ($old -eq 'new' -or $old -eq 'keep|<none>') {
        $k.DeleteValue('TypeOverlay', $false)
      } elseif ($old.StartsWith('keep|')) {
        $k.SetValue('TypeOverlay', $old.Substring(5))
      }
      $empty = ($k.SubKeyCount -eq 0)
      $k.Close()
      # the key was made by Adlany's Look and nothing else uses it: remove it
      if ($old -eq 'new' -and $empty) { $cu.DeleteSubKey($path, $false) }
    }
    $bk.Close()
    $cu.DeleteSubKeyTree($backupPath, $false)
  }
  Write-Host '  App badges removed.'
  exit 0
}

$done = @{}
$count = 0
$bk = $cu.CreateSubKey($backupPath)
foreach ($ext in $exts) {
  $p = Get-ProgId $ext
  if (-not $p -or $done.ContainsKey($p)) { continue }
  $done[$p] = 1
  if ($drawn -contains $ext) { $icon = '' }
  else {
    $icon = Get-Icon $p
    if (-not $icon) { continue }
  }

  $path = "Software\Classes\$p"
  $k = $cu.OpenSubKey($path, $true)
  if ($bk.GetValue($p) -eq $null) {
    if ($k -eq $null) { $bk.SetValue($p, 'new') }
    else {
      $old = $k.GetValue('TypeOverlay')
      if ($old -eq $null) { $bk.SetValue($p, 'keep|<none>') } else { $bk.SetValue($p, "keep|$old") }
    }
  }
  if ($k -eq $null) {
    $k = $cu.CreateSubKey($path)
    # keep the name and settings of this file type exactly as they are
    $src = $lm.OpenSubKey("Software\Classes\$p")
    if ($src -ne $null) {
      foreach ($n in $src.GetValueNames()) {
        if ($n -eq 'TypeOverlay') { continue }
        $k.SetValue($n, $src.GetValue($n, $null, 'DoNotExpandEnvironmentNames'), $src.GetValueKind($n))
      }
      $src.Close()
    }
  }
  $k.SetValue('TypeOverlay', $icon)
  $k.Close()
  $count++
}
$bk.Close()
Write-Host "  App badges added to $count file types."
