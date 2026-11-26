# Pubblica una nuova versione di TapTranscriber PC nelle Releases di github.com/tapinilife/taptranscriber-pc (pubblico).
# L'app installata la vede da sola all'avvio e propone l'aggiornamento con le novità.
#
# Uso:  .\strumenti\pubblica.ps1 -Versione 1.1.0 -Note "- Cosa cambia`n- Altra novità"
#       aggiungi -SoloLocale per creare l'installatore senza pubblicarlo.
# Le credenziali GitHub sono quelle già salvate da Git (Git Credential Manager): niente chiavi nel progetto.

param(
    [Parameter(Mandatory = $true)][string]$Versione,
    [string]$Note = "",
    [switch]$SoloLocale
)

$ErrorActionPreference = "Stop"
$repo = "tapinilife/taptranscriber-pc"
$root = Split-Path $PSScriptRoot -Parent
$progetto = Join-Path $root "src\TapTranscriberPC\TapTranscriberPC.csproj"
# .NET 10 SDK: quello installato per l'utente (senza amministratore) se c'è, altrimenti quello di sistema
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

Push-Location $root
try {
    # 1) Versione nel progetto
    $xml = [IO.File]::ReadAllText($progetto)
    $xml = $xml -replace '<Version>[^<]*</Version>', "<Version>$Versione</Version>"
    [IO.File]::WriteAllText($progetto, $xml, (New-Object Text.UTF8Encoding $false))

    # 2) Compilazione (usa il .NET Desktop Runtime installato: l'eseguibile resta piccolo)
    Write-Host "Compilo la versione $Versione..."
    if (Test-Path pubblica) { Remove-Item pubblica -Recurse -Force }
    & $dotnet publish $progetto -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o pubblica -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Compilazione fallita." }
    Get-ChildItem pubblica -Filter *.pdb | Remove-Item

    # 3) Installatore + impronta SHA-256 (l'app la controlla prima di installare)
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw "Inno Setup 6 non trovato (winget install JRSoftware.InnoSetup)." }
    & $iscc "/DVersione=$Versione" "/Q" "installatore\TapTranscriberPC.iss"
    if ($LASTEXITCODE -ne 0) { throw "Installatore non creato." }
    $setup = Join-Path $root "dist\TapTranscriberPC-Setup-$Versione.exe"
    $hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLower()
    [IO.File]::WriteAllText("$setup.sha256", "$hash  TapTranscriberPC-Setup-$Versione.exe`n")
    Write-Host ("Installatore: {0} ({1:N1} MB)" -f $setup, ((Get-Item $setup).Length / 1MB))
    if ($SoloLocale) { return }

    # 4) Release su GitHub (il token non viene mai stampato)
    $req = [IO.Path]::GetTempFileName()
    [IO.File]::WriteAllText($req, "protocol=https`nhost=github.com`n`n")
    $cred = cmd /c "git credential fill < `"$req`""
    Remove-Item $req
    $token = ($cred | Where-Object { $_ -like "password=*" }) -replace '^password=', ''
    if (-not $token) { throw "Credenziali GitHub non trovate: fai un 'git push' manuale una volta per salvarle." }
    $headers = @{ Authorization = "Bearer $token"; Accept = "application/vnd.github+json"; "User-Agent" = "taptranscriber-pubblica" }

    $tag = "v$Versione"
    $body = @{ tag_name = $tag; target_commitish = "main"; name = "TapTranscriber PC $Versione"; body = $Note } | ConvertTo-Json
    $rel = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$repo/releases" -Headers $headers `
        -Body ([Text.Encoding]::UTF8.GetBytes($body)) -ContentType "application/json; charset=utf-8"
    foreach ($f in @($setup, "$setup.sha256")) {
        $nome = Split-Path $f -Leaf
        $tipo = if ($f.EndsWith(".exe")) { "application/vnd.microsoft.portable-executable" } else { "text/plain" }
        $null = Invoke-RestMethod -Method Post -Uri "https://uploads.github.com/repos/$repo/releases/$($rel.id)/assets?name=$nome" `
            -Headers $headers -InFile $f -ContentType $tipo
    }
    Write-Host "Pubblicata: $($rel.html_url)"
}
finally {
    Pop-Location
}
