using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OptimizerWpf.Services;

internal static class StartupEvidenceCatalog
{
    private static readonly string[] Keys = { "StartupEvidence_Scope", "StartupEvidence_Run", "StartupEvidence_Parked", "StartupEvidence_Timing", "StartupEvidence_Unknown", "ProcessEvidence_Session", "ProcessEvidence_Started", "ProcessEvidence_Private", "ProcessEvidence_Cpu", "ProcessEvidence_Scope" };
    private static readonly Dictionary<string, string[]> Labels = new()
    {
        ["el"] = new[] { "Εγγραφές Run μητρώου και ανενεργές εγγραφές GearWin, όχι πλήρης απογραφή εκκίνησης των Windows.", "Εγγραφή Run", "Ανενεργή εγγραφή GearWin", "Εκτίμηση έναρξης διεργασίας μετά τον Explorer· δεν μετρά καθυστέρηση σύνδεσης.", "Δεν υπάρχει μοναδική παρατήρηση έναρξης.", "Συνεδρία", "Έναρξη", "Ιδιωτική μνήμη", "Συνολικός χρόνος CPU", "Έως 25 διεργασίες με τη μεγαλύτερη παρατηρημένη μνήμη εργασίας." },
        ["en"] = new[] { "Registry Run entries and parked GearWin entries, not a complete Windows startup inventory.", "Run registration", "Parked GearWin entry", "Estimated process start after Explorer; not a measurement of sign-in delay.", "No unique start observation.", "Session", "Started", "Private memory", "Cumulative CPU time", "Up to 25 processes ranked by observed working set." },
        ["de"] = new[] { "Run-Registrierungseinträge und abgelegte GearWin-Einträge; keine vollständige Windows-Startliste.", "Run-Eintrag", "Abgelegter GearWin-Eintrag", "Geschätzter Prozessstart nach Explorer; keine Messung der Anmeldeverzögerung.", "Keine eindeutige Startbeobachtung.", "Sitzung", "Startzeit", "Privater Speicher", "Kumulierte CPU-Zeit", "Bis zu 25 Prozesse nach beobachtetem Arbeitssatz." },
        ["fr"] = new[] { "Entrées Run du registre et entrées mises de côté par GearWin ; inventaire Windows non exhaustif.", "Entrée Run", "Entrée GearWin désactivée", "Démarrage estimé après Explorer ; ne mesure pas le délai de connexion.", "Aucune observation de démarrage unique.", "Session", "Démarrage", "Mémoire privée", "Temps CPU cumulé", "Jusqu’à 25 processus classés par mémoire de travail observée." },
        ["es"] = new[] { "Entradas Run del registro y entradas apartadas por GearWin; no es un inventario completo de Windows.", "Entrada Run", "Entrada apartada por GearWin", "Inicio estimado tras Explorer; no mide el retraso del inicio de sesión.", "No hay una observación de inicio única.", "Sesión", "Inicio", "Memoria privada", "Tiempo de CPU acumulado", "Hasta 25 procesos ordenados por memoria de trabajo observada." },
        ["ko"] = new[] { "레지스트리 Run 및 GearWin 비활성 항목이며 전체 Windows 시작 목록이 아닙니다.", "Run 등록", "GearWin 비활성 항목", "Explorer 이후의 프로세스 시작 추정이며 로그인 지연 측정이 아닙니다.", "고유한 시작 관찰이 없습니다.", "세션", "시작 시간", "개인 메모리", "누적 CPU 시간", "관찰된 작업 집합 기준 최대 25개 프로세스." },
        ["zh"] = new[] { "注册表 Run 项和 GearWin 暂存项，并非完整 Windows 启动清单。", "Run 注册项", "GearWin 暂存项", "Explorer 启动后的进程启动估计；不衡量登录延迟。", "无唯一启动观测。", "会话", "启动时间", "专用内存", "累计 CPU 时间", "按观测到的工作集排序，最多 25 个进程。" },
        ["it"] = new[] { "Voci Run del registro e voci accantonate da GearWin; inventario Windows non completo.", "Voce Run", "Voce accantonata da GearWin", "Avvio stimato dopo Explorer; non misura il ritardo di accesso.", "Nessuna osservazione univoca di avvio.", "Sessione", "Avvio", "Memoria privata", "Tempo CPU cumulativo", "Fino a 25 processi ordinati per working set osservato." },
        ["ru"] = new[] { "Записи Run реестра и отложенные записи GearWin; не полный список автозагрузки Windows.", "Запись Run", "Отложенная запись GearWin", "Оценка запуска после Explorer; не измерение задержки входа.", "Нет однозначного наблюдения запуска.", "Сеанс", "Время запуска", "Частная память", "Суммарное время ЦП", "До 25 процессов по наблюдаемому рабочему набору." },
        ["ja"] = new[] { "レジストリの Run 項目と GearWin の退避項目であり、Windows の完全な一覧ではありません。", "Run 登録", "GearWin 退避項目", "Explorer 後のプロセス起動推定。サインイン遅延の測定ではありません。", "一意の起動観測がありません。", "セッション", "開始時刻", "プライベート メモリ", "累積 CPU 時間", "観測されたワーキング セット順に最大25プロセス。" },
        ["pt"] = new[] { "Entradas Run do registo e entradas guardadas pelo GearWin; não é um inventário completo do Windows.", "Entrada Run", "Entrada guardada pelo GearWin", "Início estimado após Explorer; não mede o atraso de início de sessão.", "Sem observação de início única.", "Sessão", "Início", "Memória privada", "Tempo de CPU acumulado", "Até 25 processos por conjunto de trabalho observado." },
        ["tr"] = new[] { "Kayıt defteri Run girişleri ve GearWin tarafından ayrılan girişler; tam Windows başlangıç listesi değildir.", "Run kaydı", "GearWin ayrılmış girişi", "Explorer sonrası tahmini işlem başlangıcı; oturum açma gecikmesi ölçümü değildir.", "Benzersiz başlangıç gözlemi yok.", "Oturum", "Başlangıç", "Özel bellek", "Birikimli CPU süresi", "Gözlenen çalışma kümesine göre en fazla 25 işlem." },
        ["ar"] = new[] { "إدخالات Run في السجل والإدخالات المعطلة في GearWin؛ ليست قائمة بدء تشغيل Windows كاملة.", "إدخال Run", "إدخال GearWin معطل", "تقدير بدء العملية بعد Explorer؛ ليس قياسًا لتأخير تسجيل الدخول.", "لا توجد ملاحظة بدء فريدة.", "الجلسة", "وقت البدء", "الذاكرة الخاصة", "وقت المعالج التراكمي", "حتى 25 عملية مرتبة حسب مجموعة العمل المرصودة." },
        ["hi"] = new[] { "रजिस्ट्री Run और GearWin में अलग रखी गई प्रविष्टियाँ; पूरी Windows स्टार्टअप सूची नहीं।", "Run प्रविष्टि", "GearWin की अलग रखी गई प्रविष्टि", "Explorer के बाद प्रक्रिया शुरू होने का अनुमान; साइन-इन देरी का मापन नहीं।", "कोई अद्वितीय आरंभ अवलोकन नहीं।", "सत्र", "आरंभ समय", "निजी मेमोरी", "संचयी CPU समय", "देखे गए वर्किंग सेट के अनुसार अधिकतम 25 प्रक्रियाएँ।" },
    };

    [ModuleInitializer]
    internal static void Register()
    {
        foreach (var (language, values) in Labels)
        {
            if (values.Length != Keys.Length) throw new InvalidOperationException("Incomplete startup evidence catalog.");
            for (int i = 0; i < Keys.Length; i++) LanguageService.AllTranslations[language].Add(Keys[i], values[i]);
        }
    }
}
