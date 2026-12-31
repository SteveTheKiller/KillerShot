param([Parameter(Mandatory=$true)][string]$AppPath)
# Command line edge cases: edit --out must take a folder or refuse an unsupported type as a usage
# error, and a recognition language typed in another case must be stored as the installed tag.
$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath $AppPath).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('KillerShot-CliOutputs-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null

function Invoke-Cli([string]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($app, $Arguments)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        $out = $process.StandardOutput.ReadToEndAsync()
        $err = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(30000)) { $process.Kill(); throw "killershot $Arguments did not finish." }
        [pscustomobject]@{ Exit = $process.ExitCode; Out = $out.GetAwaiter().GetResult(); Err = $err.GetAwaiter().GetResult() }
    }
    finally { $process.Dispose() }
}

try {
    Add-Type -AssemblyName PresentationCore
    $pixels = [byte[]]::new(16 * 16 * 4)
    $bitmap = [Windows.Media.Imaging.BitmapSource]::Create(16, 16, 96, 96, [Windows.Media.PixelFormats]::Bgra32, $null, $pixels, 64)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $source = Join-Path $work 'source.png'
    $stream = [IO.File]::Create($source)
    try { $encoder.Save($stream) } finally { $stream.Dispose() }

    $bmp = Invoke-Cli "edit `"$source`" --margin 2 --out `"$(Join-Path $work 'y.bmp')`""
    if ($bmp.Exit -ne 2) { throw "edit --out y.bmp exited $($bmp.Exit), expected usage error 2. $($bmp.Err)" }
    Write-Output 'PASS: edit --out with an unsupported type is a usage error'

    $folder = Join-Path $work 'out'
    New-Item -ItemType Directory -Path $folder | Out-Null
    $toFolder = Invoke-Cli "edit `"$source`" --margin 2 --out `"$folder`""
    if ($toFolder.Exit -ne 0 -or @(Get-ChildItem -LiteralPath $folder -File).Count -ne 1) {
        throw "edit --out <folder> exited $($toFolder.Exit) with $(@(Get-ChildItem -LiteralPath $folder -File).Count) files. $($toFolder.Err)"
    }
    Write-Output 'PASS: edit --out with a folder saves one file inside it'

    $jpg = Join-Path $work 'converted.jpg'
    $converted = Invoke-Cli "edit `"$source`" --out `"$jpg`" --quality 20 --json"
    if ($converted.Exit -ne 0 -or ((($converted.Out | ConvertFrom-Json).steps) -join ', ') -ne 'convert jpg, quality 20' -or [IO.File]::ReadAllBytes($jpg)[0] -ne 0xFF) {
        throw "edit --out converted.jpg --quality 20 exited $($converted.Exit). $($converted.Out)$($converted.Err)"
    }
    Write-Output 'PASS: edit saves a PNG as a JPEG with nothing else done to it'

    # The source is clear all over, and a JPEG can't be. It came out black.
    $stream = [IO.File]::OpenRead($jpg)
    try {
        $shown = [Windows.Media.Imaging.BitmapDecoder]::Create($stream, 'None', 'OnLoad').Frames[0]
        $gray = [Windows.Media.Imaging.FormatConvertedBitmap]::new($shown, [Windows.Media.PixelFormats]::Gray8, $null, 0)
        $dot = [byte[]]::new(1)
        $gray.CopyPixels([Windows.Int32Rect]::new(8, 8, 1, 1), $dot, 1, 0)
    }
    finally { $stream.Dispose() }
    if ($dot[0] -lt 250) { throw "A clear PNG saved as a JPEG has gray $($dot[0]) where it was clear, not white." }
    Write-Output 'PASS: what is clear in a PNG is white in the JPEG'

    # The README's way to read an exit code from a script.
    $run = Start-Process $app -ArgumentList '--cli', 'qr', (Join-Path $work 'missing.png'), '--json' -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $work 'qr.json') -RedirectStandardError (Join-Path $work 'qr.err')
    if ($run.ExitCode -ne 1) { throw "The README's Start-Process -Wait -PassThru pattern read exit code $($run.ExitCode), expected 1." }
    Write-Output 'PASS: the documented Start-Process pattern reads the command exit code'

    # KillerMCP finds its KillerShot tools by reading these. version must print a bare version
    # number, and each command it offers must start a help line, so a help rewrite that moves
    # one of them silently drops a tool.
    $version = Invoke-Cli 'version'
    $parsed = $null
    if ($version.Exit -ne 0 -or -not [version]::TryParse($version.Out.Trim(), [ref]$parsed)) {
        throw "version printed '$($version.Out.Trim())' with exit $($version.Exit); KillerMCP needs a bare version number."
    }
    $help = (Invoke-Cli 'help').Out
    foreach ($command in 'text', 'qr', 'recording', 'edit') {
        if (-not [regex]::IsMatch($help, '^\s*' + $command + '(?=\s|$)', 'Multiline')) { throw "help no longer has a line starting with '$command', so KillerMCP drops that tool." }
    }
    if (-not [regex]::IsMatch($help, '^\s*--search\s+<words>', 'Multiline')) { throw "help no longer lists '--search <words>', so KillerMCP drops recent search." }
    if (-not [regex]::IsMatch($help, '^\s*--clipboard, --no-clipboard\s+Copy the finished file', 'Multiline')) { throw "help no longer lists record's '--clipboard, --no-clipboard', so KillerMCP stops leaving the clipboard alone during recordings." }
    if (-not $help.Contains('text --languages')) { throw "help no longer mentions 'text --languages', so KillerMCP drops the language list." }
    Write-Output 'PASS: version and help keep the lines KillerMCP discovers tools from'

    $languages = (Invoke-Cli 'text --languages --json').Out | ConvertFrom-Json
    $tag = @($languages.languages)[0].tag
    if ($tag) {
        $before = $languages.chosen
        $mixed = -join ($tag.ToCharArray() | ForEach-Object -Begin { $i = 0 } -Process { if ($i++ % 2) { "$_".ToUpperInvariant() } else { "$_".ToLowerInvariant() } })
        try {
            $set = Invoke-Cli "settings --set text.language=$mixed"
            if ($set.Exit -ne 0) { throw "settings --set text.language=$mixed exited $($set.Exit). $($set.Err)" }
            $after = (Invoke-Cli 'text --languages --json').Out | ConvertFrom-Json
            if ($after.chosen -cne $tag) { throw "A language typed as $mixed was stored as '$($after.chosen)', not the installed tag $tag." }
            Write-Output "PASS: a language typed as $mixed is stored as $tag"
        }
        finally { Invoke-Cli ('settings --set text.language=' + $(if ($before) { $before } else { 'windows' })) | Out-Null }
    }
    else { Write-Output 'SKIP: no recognition language is installed' }
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
