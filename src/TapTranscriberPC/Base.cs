global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Threading;
global using System.Threading.Tasks;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TapTranscriberPC;

/// <summary>Cartelle dell'app: tutto nel profilo dell'utente, niente diritti da amministratore.</summary>
static class Percorsi
{
    public static string Dati { get; } = Crea(Fotografie.Attive
        ? Path.Combine(Fotografie.Cartella!, "dati")   // prove di sviluppo: mai i dati veri
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TapTranscriberPC"));

    public static string Archivio => Crea(Path.Combine(Dati, "Archivio"));
    public static string Lavori => Crea(Path.Combine(Dati, "Lavori"));
    public static string Impostazioni => Path.Combine(Dati, "impostazioni.json");
    public static string Chiavi => Path.Combine(Dati, "chiavi.dat");
    public static string Coda => Path.Combine(Dati, "coda.dat");
    public static string Errori => Path.Combine(Dati, "errori.log");
    public static string Eseguibile => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TapTranscriberPC.exe");

    static string Crea(string p)
    {
        Directory.CreateDirectory(p);
        return p;
    }
}

/// <summary>
/// Cifratura con la protezione dati di Windows (DPAPI): i file li può aprire solo
/// questo utente Windows su questo PC. Copiati altrove sono illeggibili.
/// </summary>
static class Cifratura
{
    static readonly byte[] Sale = Encoding.UTF8.GetBytes("TapTranscriberPC/1");

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] Proteggi(byte[] dati) => ProtectedData.Protect(dati, Sale, DataProtectionScope.CurrentUser);
    public static byte[] Sblocca(byte[] dati) => ProtectedData.Unprotect(dati, Sale, DataProtectionScope.CurrentUser);

    /// <summary>Scrive in modo sicuro: prima un file temporaneo, poi lo sostituisce (niente file a metà).</summary>
    public static void ScriviFile(string percorso, byte[] dati, bool cifra = true)
    {
        var tmp = percorso + ".tmp";
        File.WriteAllBytes(tmp, cifra ? Proteggi(dati) : dati);
        File.Move(tmp, percorso, overwrite: true);
    }

    public static byte[]? LeggiFile(string percorso, bool cifrato = true)
    {
        if (!File.Exists(percorso)) return null;
        var b = File.ReadAllBytes(percorso);
        return cifrato ? Sblocca(b) : b;
    }

    public static void ScriviJson<T>(string percorso, T valore, bool cifra = true) =>
        ScriviFile(percorso, JsonSerializer.SerializeToUtf8Bytes(valore, Json), cifra);

    public static T? LeggiJson<T>(string percorso, bool cifrato = true) where T : class
    {
        try
        {
            var b = LeggiFile(percorso, cifrato);
            return b == null ? null : JsonSerializer.Deserialize<T>(b, Json);
        }
        catch (Exception e)
        {
            Registro.Errore($"Lettura {Path.GetFileName(percorso)}", e);
            return null;
        }
    }
}

/// <summary>Piccolo registro degli errori, solo locale (serve per capire i problemi). Niente testi né chiavi.</summary>
static class Registro
{
    static readonly object Blocco = new();

    public static void Errore(string dove, Exception e) => Scrivi($"{dove}: {e.GetType().Name}: {e.Message}");

    public static void Scrivi(string riga)
    {
        try
        {
            lock (Blocco)
            {
                var f = new FileInfo(Percorsi.Errori);
                if (f.Exists && f.Length > 512 * 1024) f.Delete();
                File.AppendAllText(Percorsi.Errori, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {riga}{Environment.NewLine}");
            }
        }
        catch { /* il registro non deve mai far fallire l'app */ }
    }
}

/// <summary>Formati di tempo all'italiana.</summary>
static class Tempo
{
    /// <summary>12:04 oppure 1:02:04</summary>
    public static string Orario(double secondi)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, secondi));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    /// <summary>58 min, 1 h 42 min, 40 s</summary>
    public static string Durata(double secondi)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, secondi));
        if (t.TotalMinutes < 1) return $"{t.Seconds} s";
        if (t.TotalHours < 1) return $"{(int)Math.Round(t.TotalMinutes)} min";
        return t.Minutes == 0 ? $"{(int)t.TotalHours} h" : $"{(int)t.TotalHours} h {t.Minutes} min";
    }

    public static string Dimensione(long byte_)
    {
        if (byte_ < 1024 * 1024) return $"{Math.Max(1, byte_ / 1024)} KB";
        if (byte_ < 1024L * 1024 * 1024) return $"{byte_ / 1024.0 / 1024:0.#} MB";
        return $"{byte_ / 1024.0 / 1024 / 1024:0.##} GB";
    }

    public static string Data(DateTime d)
    {
        var oggi = DateTime.Today;
        if (d.Date == oggi) return $"oggi {d:HH:mm}";
        if (d.Date == oggi.AddDays(-1)) return $"ieri {d:HH:mm}";
        return d.ToString(d.Year == oggi.Year ? "d MMM" : "d MMM yyyy", Cultura);
    }

    public static readonly System.Globalization.CultureInfo Cultura = new("it-IT");
}
