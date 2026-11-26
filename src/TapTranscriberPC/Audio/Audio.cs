using System.Runtime.InteropServices;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace TapTranscriberPC;

/// <summary>Codifica e decodifica Opus (voce, 16 kHz mono): pochi KB al minuto, accettato da tutti i servizi.</summary>
static class AudioUtil
{
    public const int Frequenza = 16_000;
    /// <summary>24 kbit/s: voce chiarissima, circa 11 MB per ora di audio.</summary>
    const int Bitrate = 24_000;

    public static byte[] CodificaOpus(short[] pcm, int quanti)
    {
        var enc = OpusCodecFactory.CreateEncoder(Frequenza, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        enc.Bitrate = Bitrate;
        enc.Complexity = 8;
        var ms = new MemoryStream();
        var ogg = new OpusOggWriteStream(enc, ms);
        ogg.WriteSamples(pcm, 0, quanti);
        ogg.Finish();
        return ms.ToArray();
    }

    public static short[] DecodificaOpus(byte[] ogg)
    {
        var dec = OpusCodecFactory.CreateDecoder(Frequenza, 1);
        var lettore = new OpusOggReadStream(dec, new MemoryStream(ogg));
        var uscita = new List<short>(Frequenza * 60);
        while (lettore.HasNextPacket)
        {
            var p = lettore.DecodeNextPacket();
            if (p != null) uscita.AddRange(p);
        }
        return uscita.ToArray();
    }

    /// <summary>WAV PCM 16 bit mono a 16 kHz (per i servizi che preferiscono il WAV).</summary>
    public static byte[] OggInWav(byte[] ogg)
    {
        var pcm = DecodificaOpus(ogg);
        var dati = MemoryMarshal.AsBytes(pcm.AsSpan());
        using var ms = new MemoryStream(44 + dati.Length);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + dati.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(Frequenza);
        w.Write(Frequenza * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(dati.Length);
        w.Write(dati);
        w.Flush();
        return ms.ToArray();
    }
}

/// <summary>
/// Apre un file audio o video e lo restituisce come voce mono a 16 kHz, un pezzo alla volta
/// (anche le registrazioni di ore non finiscono tutte in memoria).
/// Usa Media Foundation di Windows; per Ogg/Opus (vocali di WhatsApp/Telegram) usa Concentus.
/// </summary>
sealed class Sorgente : IDisposable
{
    public static readonly string[] Estensioni =
    [
        ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".opus", ".oga",
        ".mp4", ".m4v", ".mov", ".3gp", ".3g2", ".wmv", ".avi", ".amr", ".webm", ".mkv",
    ];

    public static bool Supportato(string file) => Estensioni.Contains(Path.GetExtension(file).ToLowerInvariant());

    readonly ISampleProvider campioni;
    readonly IDisposable risorsa;
    public TimeSpan Durata { get; }

    public Sorgente(string file)
    {
        var est = Path.GetExtension(file).ToLowerInvariant();
        if (est is ".ogg" or ".opus" or ".oga" && LettoreOpus.Prova(file) is { } opus)
        {
            campioni = opus;
            risorsa = opus;
            Durata = opus.Durata;
            return;
        }
        MediaFoundationReader mf;
        try
        {
            mf = new MediaFoundationReader(file);
        }
        catch (Exception e)
        {
            throw new InvalidDataException(
                $"Windows non riesce ad aprire questo formato ({est}). " +
                "Per ogg/webm/mkv può servire l'estensione gratuita \"Web Media Extensions\" dal Microsoft Store.", e);
        }
        risorsa = mf;
        Durata = mf.TotalTime;
        ISampleProvider s = mf.ToSampleProvider();
        if (s.WaveFormat.Channels == 2) s = new StereoToMonoSampleProvider(s) { LeftVolume = 0.5f, RightVolume = 0.5f };
        else if (s.WaveFormat.Channels > 2) s = new Monofonia(s);
        if (s.WaveFormat.SampleRate != AudioUtil.Frequenza) s = new WdlResamplingSampleProvider(s, AudioUtil.Frequenza);
        campioni = s;
    }

    public int Leggi(float[] buffer, int offset, int quanti) => campioni.Read(buffer, offset, quanti);

    public void Dispose() => risorsa.Dispose();

    /// <summary>Media di tutti i canali (5.1 e simili).</summary>
    sealed class Monofonia(ISampleProvider sorgente) : ISampleProvider
    {
        readonly int canali = sorgente.WaveFormat.Channels;
        float[] appoggio = [];
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sorgente.WaveFormat.SampleRate, 1);

        public int Read(float[] buffer, int offset, int count)
        {
            if (appoggio.Length < count * canali) appoggio = new float[count * canali];
            var letti = sorgente.Read(appoggio, 0, count * canali) / canali;
            for (var i = 0; i < letti; i++)
            {
                float somma = 0;
                for (var c = 0; c < canali; c++) somma += appoggio[i * canali + c];
                buffer[offset + i] = somma / canali;
            }
            return letti;
        }
    }
}

/// <summary>Legge un file Ogg Opus già a 16 kHz mono (il decoder Opus converte da solo).</summary>
sealed class LettoreOpus : ISampleProvider, IDisposable
{
    readonly FileStream file;
    readonly OpusOggReadStream ogg;
    short[] attuale = [];
    int pos;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(AudioUtil.Frequenza, 1);
    public TimeSpan Durata { get; }

    LettoreOpus(FileStream f, OpusOggReadStream o)
    {
        file = f;
        ogg = o;
        try { Durata = o.TotalTime; } catch { Durata = TimeSpan.Zero; }
    }

    /// <summary>null se non è Opus (per esempio Ogg Vorbis): allora si prova con Windows.</summary>
    public static LettoreOpus? Prova(string percorso)
    {
        FileStream? f = null;
        try
        {
            f = File.OpenRead(percorso);
            var o = new OpusOggReadStream(OpusCodecFactory.CreateDecoder(AudioUtil.Frequenza, 1), f);
            if (!o.HasNextPacket || o.LastError != null) throw new InvalidDataException(o.LastError);
            return new LettoreOpus(f, o);
        }
        catch
        {
            f?.Dispose();
            return null;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var scritti = 0;
        while (scritti < count)
        {
            if (pos >= attuale.Length)
            {
                if (!ogg.HasNextPacket) break;
                attuale = ogg.DecodeNextPacket() ?? [];
                pos = 0;
                continue;
            }
            var n = Math.Min(count - scritti, attuale.Length - pos);
            for (var i = 0; i < n; i++) buffer[offset + scritti + i] = attuale[pos + i] / 32768f;
            pos += n;
            scritti += n;
        }
        return scritti;
    }

    public void Dispose() => file.Dispose();
}

/// <summary>
/// Divide l'audio in pezzi da circa 5 minuti, tagliando nel punto più silenzioso
/// (mai a metà parola), e codifica ogni pezzo in Opus. I pezzi vanno su disco cifrati.
/// </summary>
static class Preparatore
{
    const int Obiettivo = 300;      // secondi
    const int CercaDa = 270;
    const int CercaA = 330;
    const int Blocco = AudioUtil.Frequenza / 10; // 0,1 s

    public static List<Pezzo> Prepara(string file, string cartella, Action<double> avanzamento, CancellationToken ct)
    {
        using var s = new Sorgente(file);
        var totale = Math.Max(1, s.Durata.TotalSeconds);
        var max = CercaA * AudioUtil.Frequenza;
        var buffer = new float[max];
        var lunghezza = 0;
        var inizio = 0.0;
        var fine = false;
        var pezzi = new List<Pezzo>();

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            while (!fine && lunghezza < max)
            {
                var n = s.Leggi(buffer, lunghezza, Math.Min(Blocco * 10, max - lunghezza));
                if (n <= 0) fine = true;
                else lunghezza += n;
            }
            if (lunghezza == 0) break;

            var taglio = fine && lunghezza <= Obiettivo * AudioUtil.Frequenza * 1.15 ? lunghezza : TrovaTaglio(buffer, lunghezza);
            if (fine && lunghezza - taglio < AudioUtil.Frequenza * 20) taglio = lunghezza; // niente codine minuscole
            pezzi.Add(SalvaPezzo(buffer, taglio, pezzi.Count, inizio, cartella));
            inizio += (double)taglio / AudioUtil.Frequenza;
            avanzamento(Math.Min(1, inizio / totale));

            Array.Copy(buffer, taglio, buffer, 0, lunghezza - taglio);
            lunghezza -= taglio;
            if (fine && lunghezza == 0) break;
        }
        if (pezzi.Count == 0) throw new InvalidDataException("Il file non contiene audio.");
        return pezzi;
    }

    /// <summary>Il punto più silenzioso (0,3 s) tra 4'30" e 5'30".</summary>
    static int TrovaTaglio(float[] b, int lunghezza)
    {
        var da = CercaDa * AudioUtil.Frequenza;
        var a = Math.Min(lunghezza, CercaA * AudioUtil.Frequenza) - 3 * Blocco;
        if (a <= da) return Math.Min(lunghezza, Obiettivo * AudioUtil.Frequenza);
        var migliore = da;
        var minimo = double.MaxValue;
        for (var p = da; p <= a; p += Blocco)
        {
            double e = 0;
            for (var i = p; i < p + 3 * Blocco; i++) e += b[i] * b[i];
            // A parità di silenzio vince il punto più vicino ai 5 minuti
            var centro = p + Blocco + Blocco / 2;
            var obiettivo = Obiettivo * AudioUtil.Frequenza;
            if (e < minimo * 0.98 || (e <= minimo * 1.02 && Math.Abs(centro - obiettivo) < Math.Abs(migliore - obiettivo)))
            {
                minimo = e;
                migliore = p + Blocco + Blocco / 2;
            }
        }
        return migliore;
    }

    static Pezzo SalvaPezzo(float[] b, int quanti, int indice, double inizio, string cartella)
    {
        var pcm = new short[quanti];
        double energia = 0;
        float picco = 0;
        for (var i = 0; i < quanti; i++)
        {
            var v = Math.Clamp(b[i], -1f, 1f);
            pcm[i] = (short)(v * 32767);
            energia += v * v;
            picco = Math.Max(picco, Math.Abs(v));
        }
        var rms = Math.Sqrt(energia / Math.Max(1, quanti));
        var pezzo = new Pezzo
        {
            Indice = indice,
            Inizio = inizio,
            Durata = (double)quanti / AudioUtil.Frequenza,
            // Silenzio vero: Whisper su un pezzo muto "inventa" frasi, meglio saltarlo
            Silenzioso = rms < 0.0015 && picco < 0.02,
        };
        Cifratura.ScriviFile(Path.Combine(cartella, pezzo.NomeFile), AudioUtil.CodificaOpus(pcm, quanti));
        return pezzo;
    }
}

/// <summary>Riproduce l'audio ridotto dell'archivio (tutti i pezzi di seguito).</summary>
sealed class Lettore : IDisposable
{
    readonly RawSourceWaveStream flusso;
    readonly WaveOutEvent uscita = new();

    public double Durata => flusso.TotalTime.TotalSeconds;
    public double Posizione => flusso.CurrentTime.TotalSeconds;
    public bool InRiproduzione => uscita.PlaybackState == PlaybackState.Playing;

    public Lettore(IEnumerable<byte[]> pezziOgg)
    {
        var ms = new MemoryStream();
        foreach (var ogg in pezziOgg)
        {
            var pcm = AudioUtil.DecodificaOpus(ogg);
            ms.Write(MemoryMarshal.AsBytes(pcm.AsSpan()));
        }
        ms.Position = 0;
        flusso = new RawSourceWaveStream(ms, new WaveFormat(AudioUtil.Frequenza, 16, 1));
        uscita.Init(flusso);
    }

    public void Suona() => uscita.Play();
    public void Pausa() => uscita.Pause();

    public void VaiA(double secondi)
    {
        var byteAlSecondo = AudioUtil.Frequenza * 2;
        var p = (long)(Math.Clamp(secondi, 0, Durata) * byteAlSecondo);
        flusso.Position = p - p % 2;
    }

    public void Dispose()
    {
        uscita.Dispose();
        flusso.Dispose();
    }
}
