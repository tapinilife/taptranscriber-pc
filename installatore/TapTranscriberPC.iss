; Installatore di TapTranscriber PC (Inno Setup 6).
; Per utente, senza diritti da amministratore. Si compila con strumenti\pubblica.ps1.

#ifndef Versione
  #define Versione "1.0.0"
#endif

[Setup]
AppId={{6B0C2E8E-4C1B-4C0E-9D55-7A1F3E2C9B41}
AppName=TapTranscriber PC
AppVersion={#Versione}
AppVerName=TapTranscriber PC {#Versione}
AppPublisher=tapinilife
AppPublisherURL=https://github.com/tapinilife/taptranscriber-pc
DefaultDirName={localappdata}\Programs\TapTranscriber PC
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=TapTranscriberPC-Setup-{#Versione}
SetupIconFile=..\src\TapTranscriberPC\Risorse\app.ico
UninstallDisplayIcon={app}\TapTranscriberPC.exe
UninstallDisplayName=TapTranscriber PC
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

[Languages]
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"

[Tasks]
Name: "desktop"; Description: "Icona sul desktop"; Flags: unchecked

[Files]
Source: "..\pubblica\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\TapTranscriber PC"; Filename: "{app}\TapTranscriberPC.exe"
Name: "{userdesktop}\TapTranscriber PC"; Filename: "{app}\TapTranscriberPC.exe"; Tasks: desktop

[Run]
; Installazione normale: casella "Avvia" alla fine. Aggiornamento silenzioso: riapre l'app da sola.
Filename: "{app}\TapTranscriberPC.exe"; Description: "Avvia TapTranscriber PC"; Flags: nowait postinstall skipifsilent
Filename: "{app}\TapTranscriberPC.exe"; Flags: nowait skipifnotsilent

[UninstallRun]
; Toglie "Invia a", la voce del menu del tasto destro e l'avvio automatico
Filename: "{app}\TapTranscriberPC.exe"; Parameters: "--disinstalla"; Flags: runhidden waituntilterminated; RunOnceId: "PulisciWindows"

[Code]
{ L'app ha bisogno di .NET 10 Desktop Runtime (gratuito, di Microsoft). Se manca lo scarica e lo installa. }

var
  PaginaDownload: TDownloadWizardPage;

function RuntimePresente: Boolean;
var
  F: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), F);
  if Result then FindClose(F);
end;

procedure InitializeWizard;
begin
  PaginaDownload := CreateDownloadPage('Componente di Windows', 'Scarico .NET 10 Desktop Runtime di Microsoft (serve una volta sola)...', nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Codice: Integer;
  Percorso: String;
begin
  Result := True;
  if (CurPageID = wpReady) and (not RuntimePresente) then
  begin
    PaginaDownload.Clear;
    PaginaDownload.Add('https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe', 'windowsdesktop-runtime-win-x64.exe', '');
    PaginaDownload.Show;
    try
      try
        PaginaDownload.Download;
        Percorso := ExpandConstant('{tmp}\windowsdesktop-runtime-win-x64.exe');
        { L'installatore di Microsoft chiede da solo la conferma di Windows }
        if (not ShellExec('', Percorso, '/install /quiet /norestart', '', SW_SHOW, ewWaitUntilTerminated, Codice)) or
           ((Codice <> 0) and (Codice <> 3010) and (Codice <> 1638)) then
        begin
          MsgBox('Non sono riuscito a installare .NET 10 Desktop Runtime (codice ' + IntToStr(Codice) + ').' + #13#10 +
                 'Puoi installarlo a mano da https://dotnet.microsoft.com/download/dotnet/10.0 e poi riprovare.', mbError, MB_OK);
          Result := False;
        end;
      except
        MsgBox('Download non riuscito: ' + GetExceptionMessage + #13#10 + 'Controlla la connessione e riprova.', mbError, MB_OK);
        Result := False;
      end;
    finally
      PaginaDownload.Hide;
    end;
  end;
end;
