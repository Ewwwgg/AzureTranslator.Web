using AzureTranslator.Web.Translation;

(string Input, ProfanityMode Mode, string Expected)[] cases =
[
    ("What a damn mess!", ProfanityMode.None, "What a damn mess!"),
    ("What a DAMN mess!", ProfanityMode.Mask, "What a **** mess!"),
    ("What a damn mess!", ProfanityMode.Delete, "What a mess!"),
    ("damnation; compound_name", ProfanityMode.Mask, "damnation; compound_name"),
    ("Це ЛАЙНО!", ProfanityMode.Mask, "Це *****!"),
    ("Це лайно!", ProfanityMode.Delete, "Це!"),
];
foreach (var (text, mode, expected) in cases)
    if (LocalTranslator.ApplyProfanity(text, mode) != expected)
        throw new InvalidOperationException($"Unexpected result for {mode}.");
Console.WriteLine($"{cases.Length}/{cases.Length} local profanity filter checks passed.");
