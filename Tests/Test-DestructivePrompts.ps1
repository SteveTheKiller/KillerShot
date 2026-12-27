param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# Enter answers a red yes only where it can be taken back. Every other prompt that deletes or discards something
# answers Enter with Cancel: ConfirmDialog.DefaultToCancel() instead of Destructive(). Reads the source only.
$ErrorActionPreference = 'Stop'
# The prompts whose yes can be taken back, by file and a piece of the code between the prompt and its Destructive().
$may = @(
    @('FileCommands.cs', 'Str_Dlg_RecycleFolderMsg'),       # the Recycle Bin or the Trash has it
    @('LibraryView.xaml.cs', 'if (recyclable) confirm.'),   # the same, for a file in the Screenshots folder
    @('App.Installation.cs', '"Uninstall KillerShot?"')     # the albums stay, and it can be installed again
)
$files = Get-ChildItem -LiteralPath $Root -Recurse -Filter *.cs |
    Where-Object { $_.FullName.Substring($Root.Length) -notmatch '\\(bin|obj|gen|Tests|shot-landing|\.claude)\\' -and $_.Name -ne 'ConfirmDialog.xaml.cs' }
$wrong = @(); $asked = 0
foreach ($file in $files) {
    $code = [IO.File]::ReadAllText($file.FullName)
    foreach ($call in [regex]::Matches($code, '\w+\.(Destructive|DefaultToCancel)\(\)')) {
        $asked++
        if ($call.Value -notlike '*Destructive()') { continue }
        $start = $code.LastIndexOf('ConfirmDialog(', $call.Index)
        $question = if ($start -lt 0) { '' } else { $code.Substring($start, $call.Index + $call.Length - $start) }
        if (-not ($may | Where-Object { $_[0] -eq $file.Name -and $question.Contains($_[1]) })) {
            $line = $code.Substring(0, $call.Index).Split("`n").Count
            $wrong += '{0}:{1} Enter answers a yes with no way back' -f $file.FullName.Substring($Root.Length + 1), $line
        }
    }
    # The dialog says yes in Confirmed. What ShowDialog returns is never true, so a prompt that reads it does nothing.
    foreach ($made in [regex]::Matches($code, '(?:var|ConfirmDialog) (\w+) = new (?:Controls\.)?ConfirmDialog\(')) {
        $rest = $code.Substring($made.Index, [Math]::Min(1200, $code.Length - $made.Index))
        $next = [regex]::Match($rest.Substring($made.Length), '= new \w*\.?\w*Dialog\(')
        if ($next.Success) { $rest = $rest.Substring(0, $made.Length + $next.Index) }
        if ($rest -match ([regex]::Escape($made.Groups[1].Value) + '\.ShowDialog\(\)\s*(==|!=)')) {
            $line = $code.Substring(0, $made.Index).Split("`n").Count
            $wrong += '{0}:{1} reads ShowDialog() instead of Confirmed, so its yes does nothing' -f $file.FullName.Substring($Root.Length + 1), $line
        }
    }
}
if ($asked -eq 0) { throw "No destructive prompt found under $Root." }
if ($wrong.Count) { $wrong | ForEach-Object { "FAIL $_" }; exit 1 }
"PASS $asked prompts that delete, discard or replace: Enter never answers a yes with no way back."
