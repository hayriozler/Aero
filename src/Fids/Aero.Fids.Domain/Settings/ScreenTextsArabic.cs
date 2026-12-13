using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Domain.Settings;

/// <summary>
/// The Arabic wording a new airport database is seeded with, by key. See <see cref="BuiltInLanguages"/>.
/// A draft: it has not been reviewed by an Arabic reader yet.
/// </summary>
internal static class ScreenTextsArabic
{
    public static readonly IReadOnlyDictionary<string, string> Texts = new Dictionary<string, string>
    {
        [RemarkCodes.Cancelled] = "ملغاة",
        [RemarkCodes.Diverted] = "تم تحويل المسار",
        [RemarkCodes.Departed] = "أقلعت",
        [RemarkCodes.Boarding] = "الصعود إلى الطائرة",
        [RemarkCodes.Landed] = "هبطت {time}",
        [RemarkCodes.Delayed] = "متأخرة {time}",
        [RemarkCodes.Expected] = "متوقعة {time}",
        [RemarkCodes.Scheduled] = "مجدولة",
        [RemarkCodes.GoToGate] = "توجه إلى البوابة",
        [RemarkCodes.GateOpen] = "البوابة مفتوحة",
        [RemarkCodes.CheckInOpen] = "تسجيل السفر مفتوح",
        [RemarkCodes.BaggageOnBelt] = "الأمتعة على السير",
        [RemarkCodes.BeltOpen] = "السير مفتوح",
        [RemarkCodes.BeltClosed] = "السير مغلق",

        ["TITLE_DEPARTURES"] = "المغادرة",
        ["TITLE_ARRIVALS"] = "الوصول",
        ["TITLE_CHECKIN"] = "تسجيل السفر",
        ["TITLE_GATE"] = "البوابة",
        ["TITLE_BELT_ARRIVAL"] = "استلام الأمتعة",
        ["TITLE_BELT_DEPARTURE"] = "تحميل الأمتعة",
        ["LABEL_DEPARTURE"] = "المغادرة {time}",
        ["LABEL_ARRIVAL"] = "الوصول {time}",

        ["COL_TIME"] = "الوقت",
        ["COL_DESTINATION"] = "الوجهة",
        ["COL_ORIGIN"] = "قادمة من",
        ["COL_FLIGHT"] = "الرحلة",
        ["COL_CHECKIN"] = "التسجيل",
        ["COL_BELT"] = "السير",
        ["COL_GATE"] = "البوابة",
        ["COL_REMARKS"] = "الملاحظات",
        ["EMPTY_DEPARTURES"] = "لا توجد رحلات مغادرة مجدولة.",
        ["EMPTY_ARRIVALS"] = "لا توجد رحلات قادمة مجدولة.",
        ["FOOT_DEPARTURES"] = "يرجى تجهيز جواز السفر وبطاقة الصعود. يُغلق تسجيل السفر قبل الإقلاع بـ 60 دقيقة.",
        ["FOOT_ARRIVALS"] = "أهلاً وسهلاً. استلام الأمتعة والمخرج في صالة الوصول.",

        ["COUNTER_CLOSED"] = "الكاونتر مغلق",
        ["COUNTER_NEXT_FLIGHT"] = "التالية: الرحلة {flight} إلى {place}، تغادر {time}",
        ["COUNTER_SIDE_TITLE"] = "الأمن",
        ["COUNTER_SIDE_1"] = "يُسمح بالسوائل في أمتعة اليد فقط في عبوات لا تزيد على 100 مل، داخل كيس بلاستيكي شفاف واحد.",
        ["COUNTER_SIDE_2"] = "توضع بنوك الطاقة والبطاريات الاحتياطية في أمتعة اليد، وليس في الأمتعة المسجلة أبداً.",
        ["COUNTER_LATER"] = "لاحقاً على هذا الكاونتر",
        ["COUNTER_FOOT"] = "يرجى تجهيز جواز السفر ورقم الحجز.",

        ["GATE_NONE"] = "لا توجد رحلات مغادرة من هذه البوابة",
        ["GATE_SIDE_TITLE"] = "الصعود إلى الطائرة",
        ["GATE_SIDE_1"] = "يتم الصعود على شكل مجموعات. يرجى الانتظار حتى يتم النداء على مجموعتكم.",
        ["GATE_SIDE_2"] = "يرجى تجهيز بطاقة الصعود وجواز السفر مفتوحين.",
        ["GATE_LATER"] = "لاحقاً من هذه البوابة",
        ["GATE_FOOT"] = "تُغلق البوابة قبل الإقلاع بـ 20 دقيقة.",

        ["BELT_NONE_ARRIVAL"] = "لا توجد أمتعة على هذا السير",
        ["BELT_NONE_DEPARTURE"] = "لا توجد رحلات على هذا السير",
        ["BELT_SIDE_ARRIVAL_1"] = "يرجى التحقق من بطاقة الأمتعة قبل أخذ الحقيبة من السير.",
        ["BELT_SIDE_ARRIVAL_2"] = "عربات الأمتعة مجانية.",
        ["BELT_SIDE_DEPARTURE"] = "يتم تحميل أمتعة الرحلة المعروضة من هذا السير.",
        ["BELT_LATER_ARRIVAL"] = "التالي على هذا السير",
        ["BELT_LATER_DEPARTURE"] = "لاحقاً على هذا السير",
        ["BELT_FOOT_ARRIVAL"] = "يرجى إبلاغ مكتب خدمات الأمتعة عن الأمتعة المفقودة أو المتضررة.",
        ["BELT_FOOT_DEPARTURE"] = "تُقبل الأمتعة عند تسجيل السفر فقط.",

        ["TITLE_FLIGHTS"] = "معلومات الرحلات",
        ["CONNECTING_TITLE"] = "جارٍ الاتصال",
        ["CONNECTING_TEXT"] = "شاشة العرض \"{name}\"",
        ["SETUP_TITLE"] = "الشاشة غير مهيأة",
        ["SETUP_HELP"] = "افتح هذه الصفحة بالعنوان {address}",
        ["UNSUPPORTED_TITLE"] = "نوع الشاشة غير مدعوم",
        ["UNSUPPORTED_TEXT"] = "شاشة العرض \"{name}\" من نوع {type}.",
        ["UNAVAILABLE_TITLE"] = "هذه الشاشة غير متاحة",
        ["ERROR_NOT_REGISTERED"] = "لا توجد شاشة عرض باسم \"{name}\" مسجلة للمستأجر \"{tenant}\".",
        ["ERROR_INACTIVE"] = "شاشة العرض \"{name}\" مسجلة لكنها غير مفعّلة.",
        ["ERROR_BANK_POSITION"] = "\"{name}\" مجموعة من {count} شاشات: أضف &screen=1 إلى &screen={count} في العنوان لتحديد هذه الشاشة.",
        ["CONNECTION_LOST"] = "انقطع الاتصال",
        ["BANK_SCREEN"] = "الشاشة {position} من {total}",
        ["BANK_PART"] = "يُعرض الجزء {part} (المتصلة: {online})",
    };
}
