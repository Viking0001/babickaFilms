& {
    $ErrorActionPreference = 'Stop'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    if (-not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Platform -ne 'Win32NT') {
        throw 'Instalace vyzaduje Windows 10 nebo 11 x64.'
    }
    if (Get-Process -Name Filmy -ErrorAction SilentlyContinue) { throw 'Nejprve zavrete aplikaci Filmy.' }
    $repo = 'https://github.com/Viking0001/babickaFilms/releases/latest/download'
    $root = Join-Path $env:LOCALAPPDATA 'BabickaFilms'
    $data = Join-Path $env:APPDATA 'BabickaFilms'
    $app = Join-Path $root 'app'
    $tmp = Join-Path $root ([guid]::NewGuid().ToString('N'))
    $next = Join-Path $tmp 'next'
    $backup = Join-Path $tmp 'previous'
    New-Item -ItemType Directory -Force -Path $tmp,$data | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    function Get-FilmyArchive($url, $hash, $folder) {
        $zip = Join-Path $tmp 'package.zip'
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip
        if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $hash) { throw 'Kontrola souboru selhala.' }
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $folder)
        Remove-Item -LiteralPath $zip
    }
    try {
        Write-Host 'Stahuji Filmy a prehravac...'
        Invoke-WebRequest -UseBasicParsing -Uri "$repo/Filmy-win-x64.zip.sha256" -OutFile "$tmp\checksum.txt"
        $sum = Get-Content -LiteralPath "$tmp\checksum.txt" -Raw
        Get-FilmyArchive "$repo/Filmy-win-x64.zip" ($sum.Trim().Split(' ')[0]) $next
        if (!(Test-Path "$next\Filmy.exe")) { throw 'V balicku chybi Filmy.exe.' }
        Get-FilmyArchive 'https://download.videolan.org/pub/videolan/vlc/3.0.24/win64/vlc-3.0.24-win64.zip' 'fcf30850371ad10c9373cc4f0f4501e7dee49e3e9ae9f20c72fb2661a1ca6323' "$tmp\player"
        if (!(Test-Path "$tmp\player\vlc-3.0.24\vlc.exe")) { throw 'V balicku chybi VLC.' }
        Move-Item -LiteralPath "$tmp\player\vlc-3.0.24" -Destination "$next\VLC"
        Write-Host 'Pripravuji vyhledavani...'
        Get-FilmyArchive 'https://github.com/Jackett/Jackett/releases/download/v0.25.267/Jackett.Binaries.Windows.zip' 'e925286a18d353506023c2941778f535c1d5c5009ae338eac37ab48bc8d06c40' "$tmp\index"
        $server = Get-ChildItem "$tmp\index" -Recurse -Filter JackettConsole.exe | Select-Object -First 1
        if (!$server) { throw 'V balicku chybi Jackett.' }
        Move-Item -LiteralPath $server.DirectoryName -Destination "$next\Jackett"
        if (!(Test-Path "$data\config.json")) {
            Copy-Item "$next\config.example.json" "$data\config.json"
        }
        if (Test-Path $app) { Move-Item $app $backup }
        try { Move-Item $next $app }
        catch {
            if (Test-Path $backup) { Move-Item $backup $app }
            throw
        }
        $desktop = [Environment]::GetFolderPath('DesktopDirectory')
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut((Join-Path $desktop 'Filmy.lnk'))
        $link.TargetPath = Join-Path $app 'Filmy.exe'
        $link.IconLocation = $link.TargetPath + ",0"
        $link.WorkingDirectory = $app
        $link.Save()
        Write-Host 'Hotovo. Na plose najdete ikonu Filmy.'
    } finally {
        if ((Test-Path $app) -or !(Test-Path $backup)) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    }
}
