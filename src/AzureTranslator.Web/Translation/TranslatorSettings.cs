namespace AzureTranslator.Web.Translation;

public sealed record TranslatorSettings(bool Azure)
{
    public int Limit => Azure ? 5000 : 500;
    public IReadOnlyDictionary<string, string> Languages => Azure ? AzureLanguages : LocalLanguages;
    private static readonly IReadOnlyDictionary<string, string> LocalLanguages = new Dictionary<string, string>
    {
        ["uk"] = "Українська", ["en"] = "Англійська"
    };
    private static readonly IReadOnlyDictionary<string, string> AzureLanguages = new Dictionary<string, string>(LocalLanguages)
    {
        ["pl"] = "Польська", ["de"] = "Німецька", ["fr"] = "Французька", ["es"] = "Іспанська",
        ["it"] = "Італійська", ["cs"] = "Чеська", ["ja"] = "Японська", ["pt"] = "Португальська",
        ["tr"] = "Турецька", ["ro"] = "Румунська"
    };
}
