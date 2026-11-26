# TapTranscriber PC

Trascrive riunioni, vocali e video su Windows, poi li riassume, li riscrive (verbale, mail, testo pulito)
e tira fuori l'elenco delle cose da fare. Usa solo i piani **gratuiti** di servizi esterni
(Groq, Cloudflare Workers AI, Mistral, Gemini): ognuno inserisce le sue chiavi.

- **Chiavi e archivio solo sul PC**, cifrati con la protezione dati di Windows (DPAPI).
- **File grandi**: divisi in pezzi da circa 5 minuti tagliati nei silenzi, poi il testo viene riunito.
- **Coda**: se la quota gratuita finisce su tutti i servizi, i file aspettano e ripartono da soli.
- **Esplora file**: "Invia a → TapTranscriber PC" e "Trascrivi con TapTranscriber" dal tasto destro.
- **Esportazione**: Word (.docx), testo, Markdown, sottotitoli (.srt).
- **Aggiornamenti** da queste Releases, in sola lettura, con le novità di ogni versione.

## Installazione

Scarica `TapTranscriberPC-Setup-x.y.z.exe` dall'ultima [release](https://github.com/tapinilife/taptranscriber-pc/releases/latest).
Si installa per il solo utente, senza diritti da amministratore (se manca, scarica .NET 10 Desktop Runtime di Microsoft).
L'app non è firmata digitalmente: al primo avvio Windows può mostrare "Windows ha protetto il PC" →
"Ulteriori informazioni" → "Esegui comunque".

## Sviluppo

- `src/TapTranscriberPC`: app WPF in C# (.NET 10), interfaccia costruita in codice.
- `src/Prova`: prove senza interfaccia (divisione audio, esportazione).
- `installatore/`: script Inno Setup.
- `strumenti/pubblica.ps1 -Versione x.y.z -Note "..."`: compila, crea l'installatore e pubblica la release.

Foto delle schermate con dati di prova (non tocca i dati veri né Windows):
`$env:TTPC_FOTO="C:\percorso\foto"; .\TapTranscriberPC.exe`
