using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace TapTranscriberPC;

/// <summary>Groq: Whisper per l'audio e modelli aperti per il testo. Non usa i dati per addestrare.</summary>
sealed class Groq : Servizio
{
    public override string Id => "groq";
    public override string Nome => "Groq";
    public override Privacy Privacy => Privacy.NonAddestra;
    public override bool Trascrive => true;
    public override bool Scrive => true;
    // Il piano gratuito ha pochi token al minuto: pezzi di testo piccoli
    public override int MaxCaratteri => 14_000;
    public override double? SecondiAlGiorno => 8 * 3600;
    public override string Descrizione => "Trascrizione e testo · circa 8 ore di audio al giorno";
    public override string SitoChiavi => "https://console.groq.com/keys";
    public override string[] PassiGuida =>
    [
        "Accedi con il tuo account Google (\"Continue with Google\"). È gratis, non serve la carta di credito.",
        "Premi \"Create API Key\", come nome scrivi TapTranscriber PC e lascia la scadenza su \"No expiration\".",
        "Premi \"Copy\": la chiave (inizia con gsk_) si vede una volta sola.",
        "Torna qui, premi Inserisci, poi Incolla e Salva.",
    ];

    static string Chiave => Chiavi.Leggi("groq");
    public override bool Configurato => Chiave.Length > 0;

    // Ogni modello ha la sua quota: se finisce sul primo si passa al secondo
    static readonly string[] ModelliAudio = ["whisper-large-v3-turbo", "whisper-large-v3"];
    static readonly string[] ModelliTesto = ["llama-3.3-70b-versatile", "openai/gpt-oss-120b", "openai/gpt-oss-20b", "llama-3.1-8b-instant"];

    public override async Task<Trascrizione> Trascrivi(byte[] audio, double durata, CancellationToken ct)
    {
        QuotaFinita? quota = null;
        foreach (var modello in ModelliAudio)
        {
            var campi = new List<(string, string)>
            {
                ("model", modello), ("response_format", "verbose_json"), ("temperature", "0"),
            };
            var lingua = Impostazioni.Correnti.Lingua;
            if (lingua.Length > 0) campi.Add(("language", lingua));
            if (lingua == "it") campi.Add(("prompt", EsempioItaliano));

            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/audio/transcriptions")
            {
                Content = Multipart(audio, "pezzo.ogg", "audio/ogg", campi.ToArray()),
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Chiave);
            try
            {
                return DaVerbose(JsonNode.Parse(await Invia(req, ct)), durata);
            }
            catch (QuotaFinita q)
            {
                quota = quota == null || q.Attesa < quota.Attesa ? q : quota;
            }
        }
        throw quota!;
    }

    public override Task<string> Scrivi(string istruzioni, string testo, CancellationToken ct) =>
        ChatOpenAi("https://api.groq.com/openai/v1/chat/completions", Chiave, ModelliTesto, istruzioni, testo, ct, maxToken: 4000);

    public override async Task Prova(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.groq.com/openai/v1/models");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Chiave);
        await Invia(req, ct);
    }
}
