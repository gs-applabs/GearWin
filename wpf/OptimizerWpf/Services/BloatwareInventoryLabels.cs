using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class BloatwareInventoryLabels
{
    [ModuleInitializer]
    internal static void Register()
    {
        string[] keys = { "Blt_Sort", "Blt_Publisher", "Blt_SignatureUnchecked" };
        Add("el", new[] { "Ταξινόμηση", "Εκδότης", "Ψηφιακή υπογραφή: δεν ελέγχθηκε" });
        Add("en", new[] { "Sort", "Publisher", "Digital signature: not checked" });
        Add("de", new[] { "Sortieren", "Herausgeber", "Digitale Signatur: nicht geprüft" });
        Add("fr", new[] { "Trier", "Éditeur", "Signature numérique : non vérifiée" });
        Add("es", new[] { "Ordenar", "Editor", "Firma digital: no comprobada" });
        Add("it", new[] { "Ordina", "Editore", "Firma digitale: non verificata" });
        Add("pt", new[] { "Ordenar", "Editor", "Assinatura digital: não verificada" });
        Add("ru", new[] { "Сортировка", "Издатель", "Цифровая подпись: не проверена" });
        Add("tr", new[] { "Sırala", "Yayıncı", "Dijital imza: kontrol edilmedi" });
        Add("zh", new[] { "排序", "发布者", "数字签名：未检查" });
        Add("ja", new[] { "並べ替え", "発行元", "デジタル署名：未確認" });
        Add("ko", new[] { "정렬", "게시자", "디지털 서명: 확인 안 됨" });
        Add("ar", new[] { "فرز", "الناشر", "التوقيع الرقمي: لم يُفحص" });
        Add("hi", new[] { "क्रमबद्ध करें", "प्रकाशक", "डिजिटल हस्ताक्षर: जाँच नहीं हुई" });
        void Add(string language, string[] values)
        {
            var catalog = LanguageService.AllTranslations[language];
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], values[i]);
        }
    }
}
