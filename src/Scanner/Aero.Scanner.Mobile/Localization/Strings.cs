using System.Globalization;

namespace Aero.Scanner.Mobile.Localization;

public static class Strings
{
    private static string _lang = "en";

    public static event Action? LanguageChanged;

    public static void SetLanguage(string languageCode)
    {
        _lang = languageCode.ToLowerInvariant() switch
        {
            "tr" => "tr",
            _ => "en"
        };
        CultureInfo.CurrentUICulture = new CultureInfo(_lang);
        LanguageChanged?.Invoke();
    }

    private static string T(string en, string tr) => _lang == "tr" ? tr : en;

    // App
    public static string AppTitle => T("AeroScan HHT", "AeroScan HHT");
    public static string ExitButton => T("EXIT", "ÇIKIŞ");
    public static string ExitPasswordTitle => T("Enter Exit Password", "Çıkış Şifresi Girin");
    public static string ExitPasswordHint => T("Password", "Şifre");
    public static string ExitConfirm => T("Confirm", "Onayla");
    public static string ExitCancel => T("Cancel", "İptal");
    public static string ExitPasswordWrong => T("Incorrect password.", "Hatalı şifre.");
    public static string ConfigErrorTitle => T("Configuration Error", "Yapılandırma Hatası");
    public static string Ok => T("OK", "Tamam");

    // Menu items
    public static string MenuArrivalFlights => T("Arrival Flights", "Varış Uçuşları");
    public static string MenuDepartureFlights => T("Departure Flights", "Gidiş Uçuşları");
    public static string MenuVehicleList => T("Vehicle List", "Araç Liste");
    public static string MenuAddVehicle => T("Add Vehicle", "Araç Ekle");
    public static string MenuUpdateVehicle => T("Update Vehicle", "Araç Güncelle");
    public static string MenuStatus => T("Status", "Durum");
    public static string MenuBagActivation => T("Bag Tag Query", "Bagaj Etiket Sorgu");
    public static string MenuBaggageUnload => T("Baggage Unload", "Bagaj İndirme");
    public static string MenuLoadBaggage => T("Load Baggage", "Bagaj Yükle");
    public static string MenuDownloadBaggage => T("Download Baggage", "Bagaj İndir");
    public static string MenuDepartureStatus => T("Departure Status", "Gidiş Durum");
    public static string MenuForceLoad => T("Force Load", "Zorla Yükle");
    public static string MenuPassengerQuery => T("Passenger Query", "Yolcu Sorgu");
    public static string MenuBaggageToUnload => T("Baggage to Unload", "İndirilecek Bagaj");
    public static string MenuDeviceQuery => T("Device Query", "Cihaz Sorgu");
    public static string MenuConnectionBaggage => T("Connection Baggage", "Connection Bagaj");

    // Sign-in
    public static string DeviceTenantNotFound => T("Unknown airport (tenant) in the device settings.", "Cihaz ayarlarındaki havalimanı (tenant) bulunamadı.");
    public static string DeviceNotAllowed => T("This device is not registered or not assigned to a company.", "Bu cihaz kayıtlı değil veya bir şirkete atanmamış.");

    // Errors
    public static string ErrorNetwork => T("Cannot reach the server. Check the connection.", "Sunucuya ulaşılamıyor. Bağlantıyı kontrol edin.");
    public static string ErrorServer => T("Server error. Please try again.", "Sunucu hatası. Lütfen tekrar deneyin.");
    public static string ErrorUnauthorized => T("This device is not allowed to use the system.", "Bu cihazın sisteme erişim izni yok.");
    public static string ErrorForbidden => T("You are not allowed to do this.", "Bu işlem için yetkiniz yok.");
    public static string ErrorRequestFailed => T("The request failed.", "İstek başarısız oldu.");
    public static string ErrorUnexpectedResponse => T("Unexpected response from the server.", "Sunucudan beklenmeyen yanıt alındı.");

    // Grid pages
    public static string GridFlight => T("Flight", "Uçuş");
    public static string GridNoRecords => T("No records.", "Kayıt yok.");
    public static string GridSelectFlight => T("Select a flight.", "Bir uçuş seçin.");
    public static string GridRecordCount(int count) => T($"{count} records", $"{count} kayıt");

    // Query pages and actions
    public static string GridReason => T("Reason", "Neden");
    public static string GridTapRow => T("Tap a row to select it.", "Seçmek için satıra dokunun.");
    public static string GridSearchHint => T("Type or scan to search.", "Aramak için yazın veya okutun.");
    public static string GridNoReasons => T("No force load reasons are defined.", "Zorla yükleme nedeni tanımlı değil.");
    public static string GridSelectReason => T("Select a reason.", "Neden seçin.");
    public static string QueryBagTagHint => T("Bag tag number", "Bagaj etiket no");
    public static string QueryPassengerHint => T("Passenger name (3+ letters)", "Yolcu adı (en az 3 harf)");
    public static string ActionLoad => T("LOAD", "YÜKLE");
    public static string ActionUnload => T("UNLOAD", "İNDİR");
    public static string ActionForceLoad => T("FORCE LOAD", "ZORLA YÜKLE");
    public static string BagLoaded(string tag) => T($"Bag {tag} loaded.", $"{tag} nolu bagaj yüklendi.");
    public static string BagUnloaded(string tag) => T($"Bag {tag} unloaded.", $"{tag} nolu bagaj indirildi.");
    public static string BagForceLoaded(string tag) => T($"Bag {tag} force loaded.", $"{tag} nolu bagaj zorla yüklendi.");
    public static string BagChangedSince(string tag, string status) => T(
        $"Bag {tag}: this scan was already recorded, and the bag is now {status}.",
        $"{tag} nolu bagaj: bu okutma zaten kaydedilmişti, bagajın durumu şimdi {status}.");

    // Flight card
    public static string FlightDeparture => T("Departure", "Kalkış");
    public static string FlightArrival => T("Arrival", "Varış");

    /// <summary>The localized text of a flight status (the enum name the API sends).</summary>
    public static string FlightStatusText(string status) => status switch
    {
        "Scheduled" => T("On time", "Zamanında"),
        "Estimated" => T("Estimated", "Tahmini"),
        "Delayed" => T("Delayed", "Rötarlı"),
        "CheckInOpen" => T("Check-in open", "Check-in açık"),
        "Boarding" => T("Boarding", "Biniş"),
        "FinalCall" => T("Final call", "Son çağrı"),
        "GateClosed" => T("Gate closed", "Kapı kapandı"),
        "Departed" => T("Departed", "Kalktı"),
        "Landed" => T("Landed", "İndi"),
        "Arrived" => T("Arrived", "Geldi"),
        "Diverted" => T("Diverted", "Yönlendirildi"),
        "Cancelled" => T("Cancelled", "İptal"),
        "Completed" => T("Completed", "Tamamlandı"),
        _ => status
    };

    // Add vehicle
    public static string AddVehicleCode => T("Vehicle code", "Araç kodu");
    public static string AddVehicleType => T("Type", "Tip");
    public static string AddVehicleClass => T("Class", "Sınıf");
    public static string AddVehicleStatus => T("Status", "Durum");
    public static string AddVehicleDestination => T("Dest.", "Dest.");
    public static string AddVehicleSave => T("SAVE", "KAYDET");
    public static string AddVehicleRequired => T("Fill in all fields.", "Tüm alanları doldurun.");
    public static string VehicleUpdated(string code) => T($"Vehicle {code} updated.", $"{code} aracı güncellendi.");
    public static string VehicleAdded(string code) => T($"Vehicle {code} added.", $"{code} aracı eklendi.");

    // Grid columns
    public static string ColBags => T("Bags", "Bagaj");
    public static string ColFlight => T("Flight", "Uçuş");
    public static string ColDate => T("Date", "Tarih");
    public static string ColTime => T("Time", "Saat");
    public static string ColOrigin => T("From", "Kalkış");
    public static string ColDestination => T("To", "Varış");
    public static string ColStatus => T("Status", "Durum");
    public static string ColRegistration => T("Reg.", "Tescil");
    public static string ColParking => T("Park", "Park Poz.");
    public static string ColTerminal => T("Term.", "Ter.");
    public static string ColGate => T("Gate", "Kapı");
    public static string ColCheckIn => T("Check-in", "Check-in");
    public static string ColChute => T("Chute", "Şut");
    public static string ColBelt => T("Belt", "Bant");
    public static string ColCompany => T("Company", "Şirket");
    public static string ColExpected => T("Exp.", "Bek.");
    public static string ColLoaded => T("Loaded", "Yük.");
    public static string ColWaiting => T("Wait.", "Bekl.");
    public static string ColMissing => T("Miss.", "Eksik");
    public static string ColReconciled => T("Recon.", "Eşl.");
    public static string ColRush => T("Rush", "Rush");
    public static string ColPriority => T("Prio.", "Öncl.");
    public static string ColUnloaded => T("Unl.", "İnd.");
    public static string ColOnAircraft => T("On A/C", "Uçakta");
    public static string ColToBelt => T("To belt", "Banta");
    public static string ColDelivered => T("Deliv.", "Teslim");
    public static string ColTransfer => T("Trf.", "Trf.");
    public static string ColUnknown => T("Unk.", "Bilinm.");
    public static string ColTag => T("Bag tag", "Bagaj etiketi");
    public static string ColPassenger => T("Passenger", "Yolcu");
    public static string ColSeq => T("Seq.", "Sıra");
    public static string ColWeight => T("Kg", "Kg");
    public static string ColClass => T("Class", "Sınıf");
    public static string ColDevice => T("Device", "Cihaz");
    public static string ColName => T("Name", "Ad");
    public static string ColSerial => T("Serial", "Seri no");
    public static string ColModel => T("Model", "Model");
    public static string ColAssigned => T("Assigned", "Atandı");
    public static string ColCode => T("Code", "Kod");
    public static string ColType => T("Type", "Tip");
    public static string ColMetric => T("Item", "Kalem");
    public static string ColCount => T("Count", "Adet");
    public static string StatOffloaded => T("Offloaded", "İndirilen");
    public static string StatToOffload => T("To be offloaded", "İndirilecek");
    public static string StatForceLoaded => T("Force loaded", "Zorla yüklenen");
    public static string StatOnward => T("Onward", "Devam eden");
    public static string StatTransferLoaded => T("Transfer loaded", "Transfer yüklenen");
    public static string StatTransferMissing => T("Transfer missing", "Transfer eksik");
    public static string StatNotBoarded => T("Not boarded pax bags", "Binmeyen yolcu bagajı");

    // Stub page
    public static string PageNotImplemented => T("This screen is under development.", "Bu ekran geliştirme aşamasındadır.");
    public static string BackButton => T("Back", "Geri");
}
