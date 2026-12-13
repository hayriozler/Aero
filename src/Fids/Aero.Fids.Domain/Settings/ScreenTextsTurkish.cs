using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Domain.Settings;

/// <summary>The Turkish wording a new airport database is seeded with, by key. See <see cref="BuiltInLanguages"/>.</summary>
internal static class ScreenTextsTurkish
{
    public static readonly IReadOnlyDictionary<string, string> Texts = new Dictionary<string, string>
    {
        [RemarkCodes.Cancelled] = "İptal",
        [RemarkCodes.Diverted] = "Başka alana yönlendirildi",
        [RemarkCodes.Departed] = "Kalktı",
        [RemarkCodes.Boarding] = "Yolcu alımı",
        [RemarkCodes.Landed] = "İndi {time}",
        [RemarkCodes.Delayed] = "Gecikmeli {time}",
        [RemarkCodes.Expected] = "Beklenen {time}",
        [RemarkCodes.Scheduled] = "Planlandı",
        [RemarkCodes.GoToGate] = "Kapıya gidin",
        [RemarkCodes.GateOpen] = "Kapı açık",
        [RemarkCodes.CheckInOpen] = "Check-in açık",
        [RemarkCodes.BaggageOnBelt] = "Bagajlar bantta",
        [RemarkCodes.BeltOpen] = "Bant açık",
        [RemarkCodes.BeltClosed] = "Bant kapalı",

        ["TITLE_DEPARTURES"] = "Gidiş",
        ["TITLE_ARRIVALS"] = "Geliş",
        ["TITLE_CHECKIN"] = "Check-in",
        ["TITLE_GATE"] = "Kapı",
        ["TITLE_BELT_ARRIVAL"] = "Bagaj teslim",
        ["TITLE_BELT_DEPARTURE"] = "Bagaj yükleme",
        ["LABEL_DEPARTURE"] = "Kalkış {time}",
        ["LABEL_ARRIVAL"] = "Varış {time}",

        ["COL_TIME"] = "Saat",
        ["COL_DESTINATION"] = "Varış yeri",
        ["COL_ORIGIN"] = "Kalkış yeri",
        ["COL_FLIGHT"] = "Uçuş",
        ["COL_CHECKIN"] = "Check-in",
        ["COL_BELT"] = "Bant",
        ["COL_GATE"] = "Kapı",
        ["COL_REMARKS"] = "Açıklama",
        ["EMPTY_DEPARTURES"] = "Planlanmış kalkış yok.",
        ["EMPTY_ARRIVALS"] = "Planlanmış geliş yok.",
        ["FOOT_DEPARTURES"] = "Pasaportunuzu ve biniş kartınızı hazır bulundurun. Check-in kalkıştan 60 dakika önce kapanır.",
        ["FOOT_ARRIVALS"] = "Hoş geldiniz. Bagaj teslim ve çıkış geliş salonundadır.",

        ["COUNTER_CLOSED"] = "Gişe kapalı",
        ["COUNTER_NEXT_FLIGHT"] = "Sıradaki: {place} uçuşu {flight}, kalkış {time}",
        ["COUNTER_SIDE_TITLE"] = "Güvenlik",
        ["COUNTER_SIDE_1"] = "El bagajındaki sıvılar en fazla 100 ml'lik kaplarda ve tek bir şeffaf poşet içinde olmalıdır.",
        ["COUNTER_SIDE_2"] = "Powerbank ve yedek piller el bagajında taşınmalı, check-in bagajına konmamalıdır.",
        ["COUNTER_LATER"] = "Bu gişede daha sonra",
        ["COUNTER_FOOT"] = "Lütfen pasaportunuzu ve rezervasyon kodunuzu hazır bulundurun.",

        ["GATE_NONE"] = "Bu kapıdan kalkış yok",
        ["GATE_SIDE_TITLE"] = "Yolcu alımı",
        ["GATE_SIDE_1"] = "Yolcu alımı gruplar halinde yapılır. Lütfen grubunuz çağrılana kadar bekleyin.",
        ["GATE_SIDE_2"] = "Biniş kartınızı ve pasaportunuzu hazır tutun.",
        ["GATE_LATER"] = "Bu kapıdan daha sonra",
        ["GATE_FOOT"] = "Kapı, kalkıştan 20 dakika önce kapanır.",

        ["BELT_NONE_ARRIVAL"] = "Bu bantta bagaj yok",
        ["BELT_NONE_DEPARTURE"] = "Bu bantta uçuş yok",
        ["BELT_SIDE_ARRIVAL_1"] = "Bantta çantanızı almadan önce bagaj etiketinizi kontrol edin.",
        ["BELT_SIDE_ARRIVAL_2"] = "Bagaj arabaları ücretsizdir.",
        ["BELT_SIDE_DEPARTURE"] = "Gösterilen uçuşun bagajları bu banttan yüklenmektedir.",
        ["BELT_LATER_ARRIVAL"] = "Bu bantta sıradaki",
        ["BELT_LATER_DEPARTURE"] = "Bu bantta daha sonra",
        ["BELT_FOOT_ARRIVAL"] = "Kayıp veya hasarlı bagajı bagaj hizmetleri masasına bildirin.",
        ["BELT_FOOT_DEPARTURE"] = "Bagaj yalnızca check-in sırasında kabul edilir.",

        ["TITLE_FLIGHTS"] = "Uçuş bilgileri",
        ["CONNECTING_TITLE"] = "Bağlanılıyor",
        ["CONNECTING_TEXT"] = "Ekran \"{name}\"",
        ["SETUP_TITLE"] = "Ekran ayarlanmamış",
        ["SETUP_HELP"] = "Bu sayfayı {address} adresiyle açın",
        ["UNSUPPORTED_TITLE"] = "Ekran türü desteklenmiyor",
        ["UNSUPPORTED_TEXT"] = "\"{name}\" ekranı {type} türünde.",
        ["UNAVAILABLE_TITLE"] = "Bu ekran kullanılamıyor",
        ["ERROR_NOT_REGISTERED"] = "\"{tenant}\" için \"{name}\" adlı bir ekran kayıtlı değil.",
        ["ERROR_INACTIVE"] = "\"{name}\" ekranı kayıtlı ancak etkin değil.",
        ["ERROR_BANK_POSITION"] = "\"{name}\" {count} ekranlık bir dizidir: bu ekranın hangisi olduğunu belirtmek için adrese &screen=1 ile &screen={count} arasında bir değer ekleyin.",
        ["CONNECTION_LOST"] = "BAĞLANTI KESİLDİ",
        ["BANK_SCREEN"] = "Ekran {position} / {total}",
        ["BANK_PART"] = "{part}. bölüm gösteriliyor ({online} ekran açık)",
    };
}
