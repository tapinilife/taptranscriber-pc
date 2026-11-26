using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace TapTranscriberPC;

/// <summary>Una versione pubblicata su GitHub.</summary>
sealed record Rilascio(Version Versione, string Note, DateTime Data, string UrlSetup, long Dimensione, string? UrlImpronta);

/// <summary>
/// Aggiornamenti dal repository PUBBLICO github.com/tapinilife/taptranscriber-pc, in sola lettura:
/// nessun token nell'app, non si invia nulla di tuo.
/// </summary>
static class Aggiornamenti
{
    public const string Repo = "tapinilife/taptranscriber-pc";
    public const string Pagina = $"https://github.com/{Repo}/releases";

    public static Version Installata { get; } =
        Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);

    static readonly HttpClient Http = Crea();

    static HttpClient Crea()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("TapTranscriberPC");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    /// <summary>Le versioni più nuove di quella installata, dalla più recente.</summary>
    public static async Task<List<Rilascio>> Novita(CancellationToken ct = default)
    {
        using var r = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases?per_page=30", ct);
        if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return [];
        r.EnsureSuccessStatusCode();
        var arr = JsonNode.Parse(await r.Content.ReadAsStringAsync(ct)) as JsonArray ?? [];
        var elenco = new List<Rilascio>();
        foreach (var n in arr)
        {
            if (n == null || n["draft"]?.GetValue<bool>() == true || n["prerelease"]?.GetValue<bool>() == true) continue;
            var tag = n["tag_name"]?.GetValue<string>()?.TrimStart('v', 'V') ?? "";
            if (!Version.TryParse(tag, out var ver) || ver <= Installata) continue;
            string? setup = null, impronta = null;
            long dimensione = 0;
            foreach (var a in n["assets"] as JsonArray ?? [])
            {
                var nome = a?["name"]?.GetValue<string>() ?? "";
                var url = a?["browser_download_url"]?.GetValue<string>();
                if (nome.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && nome.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    setup = url;
                    dimensione = a?["size"]?.GetValue<long>() ?? 0;
                }
                else if (nome.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) impronta = url;
            }
            if (setup == null) continue;
            var data = DateTime.TryParse(n["published_at"]?.GetValue<string>(), out var d) ? d : DateTime.Now;
            elenco.Add(new Rilascio(ver, n["body"]?.GetValue<string>()?.Trim() ?? "", data, setup, dimensione, impronta));
        }
        return elenco.OrderByDescending(x => x.Versione).ToList();
    }

    /// <summary>Scarica l'installatore e controlla l'impronta SHA-256 pubblicata con la versione.</summary>
    public static async Task<string> Scarica(Rilascio r, Action<double> avanzamento, CancellationToken ct)
    {
        if (r.UrlImpronta == null) throw new InvalidDataException("La versione non ha l'impronta di controllo: aggiornamento annullato.");
        var attesa = (await Http.GetStringAsync(r.UrlImpronta, ct)).Trim().Split(' ', '\t', '\n')[0].ToLowerInvariant();

        var cartella = Path.Combine(Path.GetTempPath(), "TapTranscriberPC-aggiornamento");
        Directory.CreateDirectory(cartella);
        var file = Path.Combine(cartella, $"TapTranscriberPC-Setup-{r.Versione.ToString(3)}.exe");

        using (var risposta = await Http.GetAsync(r.UrlSetup, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            risposta.EnsureSuccessStatusCode();
            var totale = risposta.Content.Headers.ContentLength ?? r.Dimensione;
            await using var da = await risposta.Content.ReadAsStreamAsync(ct);
            await using var a = File.Create(file);
            var buf = new byte[81920];
            long fatto = 0;
            int n;
            while ((n = await da.ReadAsync(buf, ct)) > 0)
            {
                await a.WriteAsync(buf.AsMemory(0, n), ct);
                fatto += n;
                if (totale > 0) avanzamento((double)fatto / totale);
            }
        }

        string calcolata;
        await using (var f = File.OpenRead(file))
            calcolata = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
        if (calcolata != attesa)
        {
            File.Delete(file);
            throw new InvalidDataException("Il file scaricato non corrisponde all'impronta pubblicata: aggiornamento annullato.");
        }
        return file;
    }

    /// <summary>Avvia l'installatore in silenzio: aggiorna e riapre l'app da solo.</summary>
    public static void Installa(string setup) =>
        Process.Start(new ProcessStartInfo(setup, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
}

/// <summary>
/// Collegamenti con Esplora file, tutti nel profilo utente (niente amministratore):
/// "Invia a", voce nel menu del tasto destro, avvio con Windows.
/// </summary>
static class IntegrazioneWindows
{
    const string Chiave = "TapTranscriberPC";
    const string Voce = "Trascrivi con TapTranscriber";
    static string Exe => Percorsi.Eseguibile;
    static string CollegamentoInviaA =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "TapTranscriber PC.lnk");

    /// <summary>Allinea Windows alle impostazioni (anche se l'app è stata spostata o aggiornata).</summary>
    public static void Applica()
    {
        var i = Impostazioni.Correnti;
        Prova(() => InviaA(i.InviaA));
        Prova(() => MenuTastoDestro(i.MenuTastoDestro));
        Prova(() => AvvioConWindows(i.AvvioConWindows));
    }

    /// <summary>Toglie tutto (lo chiama il disinstallatore).</summary>
    public static void Pulisci()
    {
        Prova(() => InviaA(false));
        Prova(() => MenuTastoDestro(false));
        Prova(() => AvvioConWindows(false));
    }

    static void Prova(Action a)
    {
        try { a(); }
        catch (Exception e) { Registro.Errore("Integrazione Windows", e); }
    }

    public static void InviaA(bool attivo)
    {
        if (!attivo)
        {
            if (File.Exists(CollegamentoInviaA)) File.Delete(CollegamentoInviaA);
            return;
        }
        var tipo = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell non disponibile");
        dynamic shell = Activator.CreateInstance(tipo)!;
        try
        {
            dynamic lnk = shell.CreateShortcut(CollegamentoInviaA);
            lnk.TargetPath = Exe;
            lnk.IconLocation = Exe + ",0";
            lnk.Description = Voce;
            lnk.Save();
            Marshal.FinalReleaseComObject(lnk);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void MenuTastoDestro(bool attivo)
    {
        using var classi = Registry.CurrentUser.CreateSubKey(@"Software\Classes\SystemFileAssociations");
        foreach (var est in Sorgente.Estensioni)
        {
            var percorso = $@"{est}\shell\{Chiave}";
            if (!attivo)
            {
                classi.DeleteSubKeyTree(percorso, throwOnMissingSubKey: false);
                continue;
            }
            using var k = classi.CreateSubKey(percorso);
            k.SetValue("MUIVerb", Voce);
            k.SetValue("Icon", $"\"{Exe}\",0");
            k.SetValue("MultiSelectModel", "Player");
            using var c = k.CreateSubKey("command");
            c.SetValue("", $"\"{Exe}\" \"%1\"");
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // le associazioni sono cambiate
    }

    public static void AvvioConWindows(bool attivo)
    {
        using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (attivo) k.SetValue(Chiave, $"\"{Exe}\" --sfondo");
        else k.DeleteValue(Chiave, throwOnMissingValue: false);
    }

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}

/// <summary>
/// Una sola copia dell'app per utente: se ne parte una seconda (per esempio da "Invia a"),
/// passa i file alla prima tramite una pipe locale e si chiude.
/// </summary>
static class Istanza
{
    // Nome stabile per utente (GetHashCode cambia a ogni avvio, qui serve sempre lo stesso)
    static readonly string Nome = "TapTranscriberPC-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserDomainName + "\\" + Environment.UserName)))[..12];
    static Mutex? mutex;

    /// <summary>Riceve file (o null = "mostra la finestra") da altre copie.</summary>
    public static event Action<string[]>? Ricevuti;

    public static bool Prima()
    {
        mutex = new Mutex(true, Nome, out var nuova);
        return nuova;
    }

    public static void InviaAllaPrima(string[] argomenti)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", Nome, PipeDirection.Out);
            c.Connect(3000);
            using var w = new StreamWriter(c, Encoding.UTF8);
            w.Write(string.Join("\n", argomenti));
        }
        catch (Exception e) { Registro.Errore("Invio alla prima istanza", e); }
    }

    public static void Ascolta() => Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                await using var s = new NamedPipeServerStream(Nome, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await s.WaitForConnectionAsync();
                using var r = new StreamReader(s, Encoding.UTF8);
                var testo = await r.ReadToEndAsync();
                Ricevuti?.Invoke(testo.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (Exception e)
            {
                Registro.Errore("Pipe", e);
                await Task.Delay(1000);
            }
        }
    });
}
