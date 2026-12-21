using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;

internal static class Release711HistoryCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Έκδοση 7.1.1", "Μαζική ανάγνωση χρήσης GPU, ανανέωση μόνο των απαιτούμενων αισθητήρων, διόρθωση αποθήκευσης θέσης widget και προεπισκόπησης dashboard. Περιλαμβάνει διορθώσεις εβδομαδιαίας συντήρησης και προστατευμένου αρχείου ενημερώσεων.");
        Add("en", "Version 7.1.1", "Bulk GPU usage sampling, refresh of requested sensors only, desktop widget position saving and dashboard preview fixes. Includes weekly maintenance and protected update log fixes.");
        Add("de", "Version 7.1.1 – Wartungsupdate", "Gebündelte GPU-Auslastungsmessung, Aktualisierung nur benötigter Sensoren, Korrekturen für Widget-Position und Dashboard-Vorschau. Korrekturen für wöchentliche Wartung und geschütztes Updateprotokoll.");
        Add("fr", "Version 7.1.1 – mise à jour de maintenance", "Lecture groupée de l’utilisation GPU, actualisation des seuls capteurs requis, corrections de la position du widget et de l’aperçu du tableau de bord. Correctifs de la maintenance hebdomadaire et du journal protégé des mises à jour.");
        Add("es", "Versión 7.1.1", "Lectura conjunta del uso de GPU, actualización solo de sensores necesarios y correcciones de posición del widget y vista previa del panel. Incluye correcciones del mantenimiento semanal y del registro protegido de actualizaciones.");
        Add("it", "Versione 7.1.1", "Lettura aggregata dell’uso GPU, aggiornamento dei soli sensori richiesti, correzioni della posizione del widget e dell’anteprima del dashboard. Include correzioni della manutenzione settimanale e del registro aggiornamenti protetto.");
        Add("pt", "Versão 7.1.1", "Leitura agregada da utilização da GPU, atualização apenas dos sensores necessários, correções da posição do widget e da pré-visualização do painel. Inclui correções da manutenção semanal e do registo protegido de atualizações.");
        Add("ru", "Версия 7.1.1", "Пакетное измерение загрузки GPU, обновление только нужных датчиков, исправления сохранения позиции виджета и предпросмотра панели. Исправления еженедельного обслуживания и защищённого журнала обновлений.");
        Add("tr", "Sürüm 7.1.1", "Toplu GPU kullanım ölçümü, yalnızca gerekli sensörlerin yenilenmesi, masaüstü aracının konumu ve pano önizlemesi için düzeltmeler. Haftalık bakım ve korumalı güncelleme günlüğü düzeltmeleri.");
        Add("zh", "版本 7.1.1", "批量读取 GPU 使用率，仅刷新所需传感器，修复桌面小组件位置保存和仪表板预览。包括每周维护和受保护更新日志的修复。");
        Add("ja", "バージョン 7.1.1", "GPU 使用率の一括取得、必要なセンサーのみの更新、デスクトップウィジェットの位置保存とダッシュボードプレビューの修正。週次メンテナンスと保護された更新ログの修正を含みます。");
        Add("ko", "버전 7.1.1", "GPU 사용률 일괄 측정, 필요한 센서만 새로 고침, 위젯 위치 저장 및 대시보드 미리 보기 수정. 주간 유지 관리와 보호된 업데이트 로그 수정 포함.");
        Add("ar", "الإصدار 7.1.1", "قياس استخدام GPU دفعة واحدة وتحديث المستشعرات المطلوبة فقط، وإصلاح حفظ موضع أداة سطح المكتب ومعاينة لوحة المعلومات. يتضمن إصلاحات الصيانة الأسبوعية وسجل التحديث المحمي.");
        Add("hi", "संस्करण 7.1.1", "GPU उपयोग का सामूहिक मापन, केवल आवश्यक सेंसर का रीफ़्रेश, डेस्कटॉप विजेट की स्थिति और डैशबोर्ड पूर्वावलोकन में सुधार। साप्ताहिक रखरखाव और सुरक्षित अपडेट लॉग के सुधार भी शामिल हैं।");
        void Add(string language, string title, string description)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("VerHist_v711Title", title);
            catalog.Add("VerHist_v711Desc", description);
        }
    }
}
