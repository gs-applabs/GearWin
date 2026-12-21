using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class HealthEvidenceCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        LanguageService.AllTranslations["el"].Add("Health_WeightedCoverage", "Κάλυψη βαρών: {0}/{1} · έλεγχοι: {2}/{3}");
        LanguageService.AllTranslations["en"].Add("Health_WeightedCoverage", "Weight coverage: {0}/{1} · checks: {2}/{3}");
        LanguageService.AllTranslations["de"].Add("Health_WeightedCoverage", "Gewichtsabdeckung: {0}/{1} · Prüfungen: {2}/{3}");
        LanguageService.AllTranslations["fr"].Add("Health_WeightedCoverage", "Couverture pondérée : {0}/{1} · contrôles : {2}/{3}");
        LanguageService.AllTranslations["es"].Add("Health_WeightedCoverage", "Cobertura ponderada: {0}/{1} · comprobaciones: {2}/{3}");
        LanguageService.AllTranslations["it"].Add("Health_WeightedCoverage", "Copertura ponderata: {0}/{1} · controlli: {2}/{3}");
        LanguageService.AllTranslations["pt"].Add("Health_WeightedCoverage", "Cobertura ponderada: {0}/{1} · verificações: {2}/{3}");
        LanguageService.AllTranslations["ru"].Add("Health_WeightedCoverage", "Покрытие весов: {0}/{1} · проверки: {2}/{3}");
        LanguageService.AllTranslations["tr"].Add("Health_WeightedCoverage", "Ağırlık kapsamı: {0}/{1} · kontroller: {2}/{3}");
        LanguageService.AllTranslations["zh"].Add("Health_WeightedCoverage", "权重覆盖：{0}/{1} · 检查：{2}/{3}");
        LanguageService.AllTranslations["ja"].Add("Health_WeightedCoverage", "重みの網羅率: {0}/{1} · チェック: {2}/{3}");
        LanguageService.AllTranslations["ko"].Add("Health_WeightedCoverage", "가중치 적용 범위: {0}/{1} · 검사: {2}/{3}");
        LanguageService.AllTranslations["ar"].Add("Health_WeightedCoverage", "تغطية الأوزان: {0}/{1} · الفحوص: {2}/{3}");
        LanguageService.AllTranslations["hi"].Add("Health_WeightedCoverage", "भार कवरेज: {0}/{1} · जाँचें: {2}/{3}");
    }
}
