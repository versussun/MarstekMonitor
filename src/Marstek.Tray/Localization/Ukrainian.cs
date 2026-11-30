namespace Marstek.Tray.Localization;

internal static class Ukrainian
{
    public static Strings Strings { get; } = new()
    {
        Watt = "Вт",
        WattHour = "Вт·год",

        Charging = "заряджається",
        Discharging = "розряджається",
        Idle = "простоює",
        EnergyOf = (remaining, rated, unit) => $"{remaining} з {rated} {unit}",
        Input = "Вхід",
        Output = "Вихід",
        OnGridPower = "від мережі",
        ReplyTime = "Час відповіді",
        LastHour = "остання година",
        MinutesAgo = m => $"−{m} хв",
        Now = "зараз",
        CollectingData = "Збираю дані…",
        TooltipPowers = (input, output) => $"Вхід {input} · вихід {output}",

        TimeLeft = duration => $"Вистачить на ≈ {duration}",
        TimeToFull = duration => $"До повного заряду ≈ {duration}",
        TooltipTimeLeft = duration => $"ще ≈ {duration}",
        TooltipTimeToFull = duration => $"до повного ≈ {duration}",
        DischargeLimitReached = "Досягнуто межі розряду",
        Minutes = m => $"{m} хв",
        HoursMinutes = (h, m) => $"{h} год {m} хв",
        Hours = h => $"{h} год",
        DaysHours = (d, h) => h == 0 ? $"{d} дн" : $"{d} дн {h} год",

        NotConfigured = "Батарею не вибрано",
        Connecting = "Підключення…",
        Online = "На зв’язку",
        UpdatedAt = t => $"Оновлено о {t:HH:mm:ss}",
        NoResponse = "Немає відповіді",
        NoResponseDataFrom = t => $"Немає відповіді, дані станом на {t:HH:mm}",
        Offline = "Немає зв’язку з батареєю",
        OfflineSince = t => $"Немає зв’язку з {t:HH:mm}",

        Seconds = "с",
        NoReply = "немає відповіді",
        Attempts = n => n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? $"{n} спроби" : $"{n} спроб",
        RequestsHint = "Запити останнього опитування і скільки часу батарея відповідала.\n" +
                       "ES.GetStatus (заряд, потужність) надсилається щоразу. Bat.GetStatus (точні Вт·год, температура) — " +
                       "лише поки живиться тільки резервна розетка, раз на 5 хв (так помітно відключення світла). " +
                       "Саме з цим запитом пов’язують зависання батареї, тому інакше він не надсилається.\n" +
                       "Кнопка оновлення запитує обидва лише в цьому випадку.",

        Settings = "Налаштування",
        BatteryIp = "IP батареї",
        Find = "Знайти",
        Port = "Порт",
        PollInterval = "Інтервал опитування, с",
        WarnAt = "Попереджати при, %",
        CriticalLevel = "Критичний рівень, %",
        DischargeDepth = "Глибина розряду (DOD), %",
        DischargeDepthHint = "Те саме значення, що в застосунку Marstek (за замовчуванням 88 %). Батарея припиняє " +
                             "розряд на рівні 100 − DOD %, тому час роботи рахується до цього рівня.",
        Language = "Мова",
        SystemLanguage = "Як у системі",
        StartWithWindows = "Запускати разом з Windows",
        CheckForUpdatesAutomatically = "Автоматично перевіряти оновлення",
        Save = "Зберегти",

        Saved = "Збережено",
        CouldNotSave = error => $"Не вдалося зберегти: {error}",
        CouldNotChangeAutostart = error => $"Не вдалося змінити автозапуск: {error}",
        Searching = "Шукаю батарею в мережі…",
        BatteryNotFound = "Батарею не знайдено. Введіть IP вручну — його можна знайти в роутері або в застосунку Marstek.",
        FoundOne = name => $"Знайдено {name}.",
        FoundSeveral = names => $"Знайдено кілька: {names}. Вибрано першу.",
        SearchFailed = error => $"Пошук не вдався: {error}",
        InvalidIp = "Введіть IP батареї, наприклад 192.168.1.63",
        InvalidPort = "Порт — число від 1 до 65535",
        InvalidInterval = (min, max) => $"Інтервал опитування — від {min} до {max} секунд (частіше батарея не встигає відповідати)",
        InvalidThresholds = "Пороги — від 0 до 95 % (0 — вимкнено)",
        CriticalNotBelowLow = "Критичний рівень має бути нижчим за поріг попередження",
        InvalidDischargeDepth = (min, max) => $"Глибина розряду — від {min} до {max} %, як налаштовано на батареї",
        StartupFailed = error => $"Не вдалося запустити Marstek Monitor:\n{error}",

        CheckForUpdates = "Перевірити оновлення",
        AppVersion = version => $"Версія {version}",
        CheckingForUpdates = "Перевіряю оновлення…",
        UpToDate = version => $"У вас остання версія ({version}).",
        UpdateCheckFailed = error => $"Не вдалося перевірити оновлення: {error}",
        DownloadUpdate = version => $"Завантажити версію {version}",
        UpdateAvailableTitle = version => $"Доступна Marstek Monitor {version}",
        UpdateAvailableMessage = current => $"У вас {current}. Натисніть, щоб відкрити сторінку завантаження.",

        Open = "Відкрити",
        RefreshNow = "Оновити зараз",
        Exit = "Вихід",

        LowChargeTitle = soc => $"Низький заряд: {soc:0} %",
        LowChargeMessage = threshold => $"Заряд знизився до порогу {threshold} %.",
        CriticalChargeTitle = soc => $"Батарея майже розряджена: {soc:0} %",
        CriticalChargeMessage = threshold => $"Заряд знизився до критичного рівня ({threshold} %).",
        ConnectionLostTitle = "Зв’язок з батареєю втрачено",
        ConnectionLostMessage = lastSeen =>
            $"Marstek не відповідає{(lastSeen is { } t ? $" з {t:HH:mm}" : "")}. Перевірте Wi-Fi батареї та мережу.",
    };
}
