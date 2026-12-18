# Windows integration test. Start TalkTimer first with automatic detection on.
# Only a newly created temporary deck is modified. Leave Office running.
$ErrorActionPreference = 'Stop'
$state = Join-Path $env:LOCALAPPDATA 'Xfun\TalkTimer\timer.xml'
$path = Join-Path $env:TEMP ("TalkTimer-" + [Guid]::NewGuid() + ".pptx")
function Wait-Session([string]$inShow) {
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        Start-Sleep -Milliseconds 250
        if (Test-Path $state) {
            try { $xml = [xml][IO.File]::ReadAllText($state) } catch { continue }
            $t = $xml.Book.Talks.Talk | Where-Object { $_.Key -eq $path }
            if ($t -and $t.InShow -eq $inShow) { return $t }
        }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "No matching session (InShow=$inShow). Verify auto mode, Office and timer."
}
$app = New-Object -ComObject PowerPoint.Application
if ($app.SlideShowWindows.Count -gt 0) { throw 'Finish existing slide shows first.' }
$deck = $app.Presentations.Add()
try {
    $null = $deck.Slides.Add(1,12)
    $null = $deck.Slides.Add(2,12)
    $deck.SaveAs($path,24)
    $window = $deck.SlideShowSettings.Run()
    $first = Wait-Session 'true'
    $window.View.Next()
    Start-Sleep -Seconds 3
    $window.View.Exit()
    $away = Wait-Session 'false'
    if ([long]$away.Used -lt 2000) { throw 'Elapsed time lost on exit' }
    Start-Sleep -Seconds 2
    $window = $deck.SlideShowSettings.Run()
    $again = Wait-Session 'true'
    if ($again.Pending -eq 'true' -or [long]$again.Used -lt [long]$away.Used) { throw 'Resume failed' }
    if ($away.AutoPaused -eq 'true' -and $again.Used -ne $away.Used) { throw 'Pause gap counted' }
    if ($away.AutoPaused -eq 'false' -and [long]$again.Used -lt ([long]$away.Used+1800)) { throw 'Continuous gap missed' }
    $window.View.Exit()
    Write-Output 'PASS PowerPoint start, next, exit and resume'
} finally {
    $deck.Close()
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
}
