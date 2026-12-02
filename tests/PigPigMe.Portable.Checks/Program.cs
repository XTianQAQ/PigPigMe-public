using PigPigMe.Core;
using PigPigMe.Portable;

var folder = Directory.CreateTempSubdirectory("PigPigMe-settings-checks-");
try
{
    var settings = new TranslationOptions
    {
        BaseUrl = "https://example.org/v1",
        Model = "custom",
        TargetLanguage = "日语"
    };
    TranslationSettings.Save(folder.FullName, settings);
    var saved = TranslationSettings.Load(folder.FullName);
    if (TranslationSettings.Origin(saved) != "https://example.org" ||
        saved.BaseUrl != settings.BaseUrl || saved.Model != settings.Model || saved.TargetLanguage != settings.TargetLanguage)
        throw new InvalidOperationException("Service settings must preserve the API path, model and language and use the HTTPS origin for the key namespace.");

    Console.WriteLine("PASS Translation settings round-trip and preserve the HTTPS origin for key lookup");
    await ReleaseUpdateChecks.Run(folder.FullName);
}
finally
{
    folder.Delete(recursive: true);
}
