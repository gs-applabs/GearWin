using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class PageFileEvidenceCatalog
{
    private static readonly string[] Keys = { "Page_UsageCurrent", "Page_UsageAllocated", "Page_UsagePeak", "Page_UsageTemporary", "Page_UsageTitle" };
    private static readonly Dictionary<string, string[]> Labels = new()
    {
        ["el"] = new[] { "Τρέχουσα χρήση", "Δεσμευμένος χώρος", "Μέγιστη καταγεγραμμένη χρήση", "Προσωρινό αρχείο", "Χρήση αρχείων σελιδοποίησης" },
        ["en"] = new[] { "Current usage", "Allocated space", "Recorded peak usage", "Temporary page file", "Page file usage" },
        ["de"] = new[] { "Aktuelle Nutzung", "Zugewiesener Speicher", "Erfasste Spitzennutzung", "Temporäre Auslagerungsdatei", "Auslagerungsdateinutzung" },
        ["fr"] = new[] { "Utilisation actuelle", "Espace alloué", "Pic d’utilisation enregistré", "Fichier d’échange temporaire", "Utilisation des fichiers d’échange" },
        ["es"] = new[] { "Uso actual", "Espacio asignado", "Pico de uso registrado", "Archivo de paginación temporal", "Uso de archivos de paginación" },
        ["ko"] = new[] { "현재 사용량", "할당된 공간", "기록된 최대 사용량", "임시 페이지 파일", "페이지 파일 사용량" },
        ["zh"] = new[] { "当前用量", "已分配空间", "记录的峰值用量", "临时分页文件", "分页文件用量" },
        ["it"] = new[] { "Utilizzo attuale", "Spazio allocato", "Picco di utilizzo registrato", "File di paging temporaneo", "Utilizzo dei file di paging" },
        ["ru"] = new[] { "Текущее использование", "Выделенное пространство", "Зафиксированный пик использования", "Временный файл подкачки", "Использование файлов подкачки" },
        ["ja"] = new[] { "現在の使用量", "割り当て領域", "記録された最大使用量", "一時ページ ファイル", "ページ ファイル使用量" },
        ["pt"] = new[] { "Utilização atual", "Espaço atribuído", "Pico de utilização registado", "Ficheiro de paginação temporário", "Utilização dos ficheiros de paginação" },
        ["tr"] = new[] { "Geçerli kullanım", "Ayrılan alan", "Kaydedilen en yüksek kullanım", "Geçici disk belleği dosyası", "Disk belleği dosyası kullanımı" },
        ["ar"] = new[] { "الاستخدام الحالي", "المساحة المخصصة", "ذروة الاستخدام المسجلة", "ملف ترحيل مؤقت", "استخدام ملفات الترحيل" },
        ["hi"] = new[] { "वर्तमान उपयोग", "आवंटित स्थान", "दर्ज अधिकतम उपयोग", "अस्थायी पेज फ़ाइल", "पेज फ़ाइल उपयोग" },
    };

    [ModuleInitializer]
    internal static void Register()
    {
        foreach (var (language, values) in Labels)
        {
            if (values.Length != Keys.Length) throw new InvalidOperationException("Incomplete page-file catalog.");
            for (int i = 0; i < Keys.Length; i++) LanguageService.AllTranslations[language].Add(Keys[i], values[i]);
        }
    }
}
