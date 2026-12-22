using System.Runtime.CompilerServices;
namespace OptimizerWpf.Services;
internal static class MigrationPreflightCatalog
{
    [ModuleInitializer]
    internal static void Register()
    {
        Add("el", "Αντιστοιχίσεις καταλόγου: {0}/{1} (όχι επιβεβαίωση διαθεσιμότητας ή εγκατάστασης).", "Επιπλέον υποψήφια στοιχεία στην αναφορά JSON ή εκτός ορίου λεπτομερειών: {0}.", "Μη υποστηριζόμενη πλατφόρμα", "Δεν εντοπίστηκε διαχειριστής πακέτων", "Άγνωστο στοιχείο: {0}", "Ασυμφωνία: {0}", "διανομή", "έκδοση", "παραλλαγή", "αρχιτεκτονική", "Άγνωστος περιορισμός");
        Add("en", "Catalog matches: {0}/{1} (not verified availability or installation).", "Additional candidates in the JSON report or beyond its detail limit: {0}.", "Unsupported platform", "Package manager not detected", "Unknown field: {0}", "Mismatch: {0}", "distribution", "version", "variant", "architecture", "Unknown constraint");
        Add("de", "Katalogtreffer: {0}/{1} (keine bestätigte Verfügbarkeit oder Installation).", "Weitere Kandidaten im JSON-Bericht oder außerhalb seines Detaillimits: {0}.", "Nicht unterstützte Plattform", "Paketmanager nicht erkannt", "Unbekanntes Feld: {0}", "Abweichung: {0}", "Distribution", "Version", "Variante", "Architektur", "Unbekannte Einschränkung");
        Add("fr", "Correspondances du catalogue : {0}/{1} (ni disponibilité ni installation vérifiée).", "Autres candidats dans le rapport JSON ou au-delà de sa limite de détail : {0}.", "Plateforme non prise en charge", "Gestionnaire de paquets non détecté", "Champ inconnu : {0}", "Incompatibilité : {0}", "distribution", "version", "variante", "architecture", "Contrainte inconnue");
        Add("es", "Coincidencias del catálogo: {0}/{1} (sin verificar disponibilidad ni instalación).", "Otros candidatos en el informe JSON o fuera de su límite de detalle: {0}.", "Plataforma no compatible", "Gestor de paquetes no detectado", "Campo desconocido: {0}", "Discrepancia: {0}", "distribución", "versión", "variante", "arquitectura", "Restricción desconocida");
        Add("it", "Corrispondenze del catalogo: {0}/{1} (disponibilità e installazione non verificate).", "Altri candidati nel rapporto JSON o oltre il limite di dettaglio: {0}.", "Piattaforma non supportata", "Gestore pacchetti non rilevato", "Campo sconosciuto: {0}", "Incompatibilità: {0}", "distribuzione", "versione", "variante", "architettura", "Vincolo sconosciuto");
        Add("pt", "Correspondências no catálogo: {0}/{1} (disponibilidade e instalação não verificadas).", "Outros candidatos no relatório JSON ou além do limite de detalhe: {0}.", "Plataforma não suportada", "Gestor de pacotes não detetado", "Campo desconhecido: {0}", "Divergência: {0}", "distribuição", "versão", "variante", "arquitetura", "Restrição desconhecida");
        Add("ru", "Совпадения в каталоге: {0}/{1} (доступность и установка не проверены).", "Другие кандидаты в отчёте JSON или за пределами детализации: {0}.", "Неподдерживаемая платформа", "Менеджер пакетов не обнаружен", "Неизвестное поле: {0}", "Несоответствие: {0}", "дистрибутив", "версия", "вариант", "архитектура", "Неизвестное ограничение");
        Add("tr", "Katalog eşleşmeleri: {0}/{1} (kullanılabilirlik veya kurulum doğrulanmadı).", "JSON raporundaki veya ayrıntı sınırı dışındaki diğer adaylar: {0}.", "Desteklenmeyen platform", "Paket yöneticisi algılanmadı", "Bilinmeyen alan: {0}", "Uyuşmazlık: {0}", "dağıtım", "sürüm", "varyant", "mimari", "Bilinmeyen kısıtlama");
        Add("zh", "目录匹配：{0}/{1}（未验证可用性或安装）。", "JSON 报告中或超出其详细记录限制的其他候选项：{0}。", "不支持的平台", "未检测到包管理器", "未知字段：{0}", "不匹配：{0}", "发行版", "版本", "变体", "架构", "未知约束");
        Add("ja", "カタログ一致：{0}/{1}（利用可能性やインストールは未確認）。", "JSON レポート内または詳細上限外の追加候補：{0}。", "未対応のプラットフォーム", "パッケージマネージャー未検出", "不明な項目：{0}", "不一致：{0}", "ディストリビューション", "バージョン", "バリアント", "アーキテクチャ", "不明な制約");
        Add("ko", "카탈로그 일치: {0}/{1} (가용성 및 설치 미확인).", "JSON 보고서 또는 세부 정보 한도 밖의 추가 후보: {0}.", "지원되지 않는 플랫폼", "패키지 관리자 미감지", "알 수 없는 필드: {0}", "불일치: {0}", "배포판", "버전", "변형", "아키텍처", "알 수 없는 제약");
        Add("ar", "مطابقات الكتالوج: {0}/{1} (لم يُتحقق من التوفر أو التثبيت).", "مرشحون إضافيون في تقرير JSON أو خارج حد التفاصيل: {0}.", "منصة غير مدعومة", "لم يُكتشف مدير الحزم", "حقل مجهول: {0}", "عدم تطابق: {0}", "التوزيعة", "الإصدار", "النسخة الفرعية", "البنية", "قيد مجهول");
        Add("hi", "कैटलॉग मिलान: {0}/{1} (उपलब्धता या स्थापना सत्यापित नहीं)।", "JSON रिपोर्ट में या विवरण सीमा से बाहर अन्य उम्मीदवार: {0}।", "असमर्थित प्लेटफ़ॉर्म", "पैकेज मैनेजर नहीं मिला", "अज्ञात फ़ील्ड: {0}", "बेमेल: {0}", "वितरण", "संस्करण", "प्रकार", "आर्किटेक्चर", "अज्ञात बाधा");
        void Add(string language, string summary, string more, string platform, string backend, string missing, string mismatch, string distribution, string version, string variant, string architecture, string unknown)
        {
            var catalog = LanguageService.AllTranslations[language];
            catalog.Add("Mig_PreflightSummary", summary);
            catalog.Add("Mig_PreflightMore", more);
            catalog.Add("Mig_PreflightPlatform", platform);
            catalog.Add("Mig_PreflightBackend", backend);
            catalog.Add("Mig_PreflightMissing", missing);
            catalog.Add("Mig_PreflightMismatch", mismatch);
            catalog.Add("Mig_PreflightDistribution", distribution);
            catalog.Add("Mig_PreflightVersion", version);
            catalog.Add("Mig_PreflightVariant", variant);
            catalog.Add("Mig_PreflightArchitecture", architecture);
            catalog.Add("Mig_PreflightUnknown", unknown);
            string[] visual = language switch
            {
                "el" => new[] { "Σύνοψη αποδεικτικών στοιχείων μεταφοράς", "Κατάσταση σχεδίου (όχι εγκατάσταση)", "Απογραφή προορισμού", "Επαλήθευση πακέτων", "Δεν ελέγχθηκε", "Βρέθηκε σε τοπικά μεταδεδομένα" },
                "en" => new[] { "Migration evidence overview", "Plan status (not installation)", "Destination inventory", "Package verification", "Not checked", "Found in local metadata" },
                "de" => new[] { "Migrationsnachweise im Überblick", "Planstatus (keine Installation)", "Zielinventar", "Paketprüfung", "Nicht geprüft", "In lokalen Metadaten gefunden" },
                "fr" => new[] { "Aperçu des éléments de migration", "État du plan (pas une installation)", "Inventaire de destination", "Vérification des paquets", "Non vérifié", "Trouvé dans les métadonnées locales" },
                "es" => new[] { "Resumen de evidencias de migración", "Estado del plan (no instalación)", "Inventario de destino", "Verificación de paquetes", "Sin comprobar", "Encontrado en metadatos locales" },
                "it" => new[] { "Riepilogo evidenze di migrazione", "Stato del piano (non installazione)", "Inventario di destinazione", "Verifica dei pacchetti", "Non verificato", "Trovato nei metadati locali" },
                "pt" => new[] { "Resumo das evidências de migração", "Estado do plano (não instalação)", "Inventário de destino", "Verificação de pacotes", "Não verificado", "Encontrado nos metadados locais" },
                "ru" => new[] { "Сводка данных миграции", "Статус плана (не установка)", "Инвентарь назначения", "Проверка пакетов", "Не проверено", "Найдено в локальных метаданных" },
                "tr" => new[] { "Geçiş kanıtı özeti", "Plan durumu (kurulum değil)", "Hedef envanteri", "Paket doğrulaması", "Kontrol edilmedi", "Yerel meta verilerde bulundu" },
                "zh" => new[] { "迁移证据概览", "计划状态（非安装）", "目标清单", "软件包验证", "未检查", "在本地元数据中找到" },
                "ja" => new[] { "移行証拠の概要", "計画の状態（インストールではない）", "宛先インベントリ", "パッケージ検証", "未確認", "ローカルメタデータに存在" },
                "ko" => new[] { "마이그레이션 증거 개요", "계획 상태 (설치 아님)", "대상 인벤토리", "패키지 검증", "확인하지 않음", "로컬 메타데이터에서 발견" },
                "ar" => new[] { "نظرة عامة على أدلة النقل", "حالة الخطة (ليست تثبيتاً)", "جرد الوجهة", "التحقق من الحزم", "لم يُفحص", "موجود في البيانات الوصفية المحلية" },
                "hi" => new[] { "माइग्रेशन साक्ष्य सारांश", "योजना स्थिति (इंस्टॉलेशन नहीं)", "गंतव्य इन्वेंट्री", "पैकेज सत्यापन", "जाँच नहीं की गई", "स्थानीय मेटाडेटा में मिला" },
                _ => new[] { "Migration evidence overview", "Plan status (not installation)", "Destination inventory", "Package verification", "Not checked", "Found in local metadata" }
            };
            string[] keys = { "Mig_VisualOverview", "Mig_VisualPlan", "Mig_VisualDestination", "Mig_VisualVerification", "Mig_VisualNotChecked", "Mig_VisualMetadata" };
            for (int i = 0; i < keys.Length; i++) catalog.Add(keys[i], visual[i]);
        }
    }
}
