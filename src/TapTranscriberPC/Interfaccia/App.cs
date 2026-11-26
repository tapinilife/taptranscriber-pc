using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace TapTranscriberPC;

static class Programma
{
    [STAThread]
    static void Main(string[] argomenti)
    {
        // Chiamato dal disinstallatore: toglie "Invia a", menu e avvio automatico
        if (argomenti.Contains("--disinstalla"))
        {
            IntegrazioneWindows.Pulisci();
            return;
        }
        if (!Istanza.Prima())
        {
            Istanza.InviaAllaPrima(argomenti.Length > 0 ? argomenti : ["--mostra"]);
            return;
        }
        new App(argomenti).Run();
    }
}

sealed class App : Application
{
    readonly string[] argomenti;
    FinestraPrincipale? finestra;
    WF.NotifyIcon? vassoio;
    Voce? ultimaFinita;
    bool avvisatoSottofondo;

    public static new App Current => (App)Application.Current;

    public App(string[] argomenti)
    {
        this.argomenti = argomenti;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += Errore;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Tema.Inizializza();
#if NET9_0_OR_GREATER
        // Aspetto Windows 11 (Fluent) che segue il tema chiaro/scuro del sistema
        ThemeMode = ThemeMode.System;
#endif
        _ = Impostazioni.Correnti;
        Archivio.Carica();
        Coda.Carica();
        if (Fotografie.Attive)
        {
            _ = Fotografie.Scatta(this);
            return;
        }
        Task.Run(IntegrazioneWindows.Applica);

        CreaVassoio();
        Istanza.Ricevuti += a => Dispatcher.BeginInvoke(() => Ricevuti(a));
        Istanza.Ascolta();
        Coda.Finito += v => Dispatcher.BeginInvoke(() => Finito(v));

        if (!Impostazioni.Correnti.PrimoAvvioFatto)
        {
            new GuidaIniziale().ShowDialog();
            Impostazioni.Correnti.PrimoAvvioFatto = true;
            Impostazioni.Correnti.Salva();
            Task.Run(IntegrazioneWindows.Applica);
        }

        Coda.Avvia();
        var files = argomenti.Where(a => !a.StartsWith("--")).ToArray();
        if (files.Length > 0) Coda.Aggiungi(files);
        if (!argomenti.Contains("--sfondo") || files.Length > 0) MostraFinestra();

        _ = ControllaAggiornamenti();
    }

    // ---------- finestra e vassoio ----------

    public void MostraFinestra(Action<FinestraPrincipale>? poi = null)
    {
        if (finestra == null)
        {
            finestra = new FinestraPrincipale();
            finestra.Closing += (_, ev) =>
            {
                if (!Impostazioni.Correnti.Sottofondo) return;
                ev.Cancel = true;
                finestra.Hide();
                if (!avvisatoSottofondo && Coda.DaFare > 0)
                {
                    avvisatoSottofondo = true;
                    Notifica("Continuo in sottofondo", "La coda va avanti. Mi trovi vicino all'orologio.");
                }
            };
            finestra.Closed += (_, _) =>
            {
                finestra = null;
                if (!Impostazioni.Correnti.Sottofondo) Esci();
            };
        }
        finestra.Show();
        if (finestra.WindowState == WindowState.Minimized) finestra.WindowState = WindowState.Normal;
        finestra.Activate();
        poi?.Invoke(finestra);
    }

    void CreaVassoio()
    {
        vassoio = new WF.NotifyIcon
        {
            Text = "TapTranscriber PC",
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Percorsi.Eseguibile) ?? System.Drawing.SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = new WF.ContextMenuStrip(),
        };
        vassoio.ContextMenuStrip.Items.Add("Apri TapTranscriber PC", null, (_, _) => Dispatcher.BeginInvoke(() => MostraFinestra()));
        vassoio.ContextMenuStrip.Items.Add("Archivio", null, (_, _) => Dispatcher.BeginInvoke(() => MostraFinestra(f => f.Vai(Sezione.Archivio))));
        vassoio.ContextMenuStrip.Items.Add(new WF.ToolStripSeparator());
        vassoio.ContextMenuStrip.Items.Add("Esci", null, (_, _) => Dispatcher.BeginInvoke(Esci));
        vassoio.MouseClick += (_, ev) =>
        {
            if (ev.Button == WF.MouseButtons.Left) Dispatcher.BeginInvoke(() => MostraFinestra());
        };
        vassoio.BalloonTipClicked += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            var v = ultimaFinita;
            MostraFinestra(f =>
            {
                if (v != null && Archivio.Voci.Any(x => x.Id == v.Id)) f.ApriVoce(v);
            });
        });
    }

    public void Notifica(string titolo, string testo)
    {
        if (vassoio == null) return;
        vassoio.BalloonTipTitle = titolo;
        vassoio.BalloonTipText = testo;
        vassoio.ShowBalloonTip(5000);
    }

    void Finito(Voce v)
    {
        ultimaFinita = v;
        var attivita = v.Attivita is { Count: > 0 } a ? $" · {a.Count} {(a.Count == 1 ? "cosa da fare" : "cose da fare")}" : "";
        Notifica("Trascrizione pronta", $"{v.Nome} · {Tempo.Durata(v.Durata)}{attivita}");
    }

    void Ricevuti(string[] a)
    {
        var files = a.Where(x => !x.StartsWith("--")).ToArray();
        if (files.Length > 0)
        {
            var n = Coda.Aggiungi(files);
            if (n == 0) Notifica("Niente da trascrivere", "Il file non è audio o video, oppure è già in coda.");
        }
        MostraFinestra(f => { if (files.Length > 0) f.Vai(Sezione.Trascrivi); });
    }

    public void Esci()
    {
        Coda.Ferma();
        if (vassoio != null)
        {
            vassoio.Visible = false;
            vassoio.Dispose();
            vassoio = null;
        }
        Shutdown();
    }

    // ---------- aggiornamenti ----------

    /// <summary>All'avvio (e poi ogni giorno se l'app resta aperta): se c'è una versione nuova la propone.</summary>
    async Task ControllaAggiornamenti()
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(4));
                var novita = await Aggiornamenti.Novita();
                Impostazioni.Correnti.UltimoControlloAggiornamenti = DateTime.Now;
                Impostazioni.Correnti.Salva();
                if (novita.Count > 0 && novita[0].Versione.ToString(3) != Impostazioni.Correnti.VersioneSaltata)
                    FinestraAggiornamento.Mostra(finestra, novita);
            }
            catch (Exception e)
            {
                Registro.Errore("Controllo aggiornamenti", e); // senza Internet non si dice nulla
            }
            await Task.Delay(TimeSpan.FromHours(24));
        }
    }

    void Errore(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Registro.Errore("Interfaccia", e.Exception);
        MessageBox.Show($"Qualcosa è andato storto:\n\n{e.Exception.Message}", "TapTranscriber PC", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
