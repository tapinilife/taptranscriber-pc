using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace TapTranscriberPC;

/// <summary>
/// Mistral (francese, server in Europa): Voxtral per l'audio, modelli con contesto lungo per il testo.
/// Nel piano gratuito addestra sui dati, ma si può spegnere: l'app lo usa solo dopo la conferma dell'utente.
/// </summary>
sealed class Mistral : Servizio
{
    public override string Id => "mistral";
    public override string Nome => "Mistral";
    public override Privacy Privacy => Privacy.AddestramentoSpento;
    public override bool Trascrive => true;
    public override bool Scrive => true;
    // Contesto da 128.000 token: una riunione di ore sta in una richiesta sola
    public override int MaxCaratteri => 250_000;
    public override string Descrizione => "Riassunti e riscrittura di riunioni lunghe · anche trascrizione";
    public override string SitoChiavi => "https://console.mistral.ai/api-keys";
    public override string[] PassiGuida =>
    [
        "Accedi (anche con Google) e scegli il piano gratuito \"Experiment\": serve solo verificare il numero di telefono, niente carta.",
        "Apri Admin → Privacy (admin.mistral.ai) e SPEGNI l'uso dei dati per l'addestramento.",
        "In \"API Keys\" premi \"Create new key\", nome TapTranscriber PC, poi copia la chiave.",
        "Torna qui, premi Inserisci, Incolla, spunta \"l'ho spento\" e Salva.",
    ];

    static string Chiave => Chiavi.Leggi("mistral");
    public override bool Configurato => Chiave.Length > 0;
    public override bool Pronto => base.Pronto && Impostazioni.Correnti.MistralAddestramentoSpento;

    static readonly string[] ModelliTesto = ["mistral-medium-latest", "mistral-large-latest", "mistral-small-latest"];

    public override async Task<Trascrizione> Trascrivi(byte[] audio, double durata, CancellationToken ct)
    {
        // Con i tempi dei segmenti Voxtral riconosce la lingua da solo (lingua e tempi insieme non sono ammessi)
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.mistral.ai/v1/audio/transcriptions")
        {
            Content = Multipart(audio, "pezzo.ogg", "audio/ogg",
                ("model", "voxtral-mini-latest"), ("timestamp_granularities", "segment")),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Chiave);
        return DaVerbose(JsonNode.Parse(await Invia(req, ct)), durata);
    }

    public override Task<string> Scrivi(string istruzioni, string testo, CancellationToken ct) =>
        ChatOpenAi("https://api.mistral.ai/v1/chat/completions", Chiave, ModelliTesto, istruzioni, testo, ct, maxToken: 16000);

    public override async Task Prova(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.mistral.ai/v1/models");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Chiave);
        await Invia(req, ct);
    }
}
