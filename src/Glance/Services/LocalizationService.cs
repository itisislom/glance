using System.Globalization;

namespace Glance.Services;

public enum AppLanguage
{
    English,
    Russian,
    Uzbek
}

/// <summary>
/// Provides high-performance, real-time multi-language localization for Glance Browser
/// supporting English (Primary), Russian, and Uzbek.
/// </summary>
public static class LocalizationService
{
    private static AppLanguage _currentLanguage = AppLanguage.English;

    public static event Action? LanguageChanged;

    private static readonly Dictionary<string, Dictionary<AppLanguage, string>> Strings = new()
    {
        // Navigation & Address Bar
        ["AddressBarPlaceholderEmpty"] = new()
        {
            [AppLanguage.English] = "Nothing here yet :(",
            [AppLanguage.Russian] = "Тут пока ничего нет :(",
            [AppLanguage.Uzbek] = "Hozircha hech narsa yo'q :("
        },
        ["AddressBarPlaceholderSearch"] = new()
        {
            [AppLanguage.English] = "Search or enter website name",
            [AppLanguage.Russian] = "Поиск или адрес веб-сайта",
            [AppLanguage.Uzbek] = "Qidiruv yoki veb-sayt manzili"
        },
        ["HomeSearchPlaceholder"] = new()
        {
            [AppLanguage.English] = "Search with {0} or enter URL...",
            [AppLanguage.Russian] = "Поиск в {0} или ввод адреса...",
            [AppLanguage.Uzbek] = "{0} orqali qidirish yoki manzil..."
        },
        ["AddSite"] = new()
        {
            [AppLanguage.English] = "Add Site",
            [AppLanguage.Russian] = "Добавить сайт",
            [AppLanguage.Uzbek] = "Sayt qo'shish"
        },

        // Tooltips
        ["TooltipBack"] = new()
        {
            [AppLanguage.English] = "Back (Alt+Left)",
            [AppLanguage.Russian] = "Назад (Alt+Left)",
            [AppLanguage.Uzbek] = "Orqaga (Alt+Left)"
        },
        ["TooltipForward"] = new()
        {
            [AppLanguage.English] = "Forward (Alt+Right)",
            [AppLanguage.Russian] = "Вперёд (Alt+Right)",
            [AppLanguage.Uzbek] = "Oldinga (Alt+Right)"
        },
        ["TooltipReload"] = new()
        {
            [AppLanguage.English] = "Reload (Ctrl+R / F5)",
            [AppLanguage.Russian] = "Обновить (Ctrl+R / F5)",
            [AppLanguage.Uzbek] = "Yangilash (Ctrl+R / F5)"
        },
        ["TooltipHideUrl"] = new()
        {
            [AppLanguage.English] = "Hide URL",
            [AppLanguage.Russian] = "Скрыть URL",
            [AppLanguage.Uzbek] = "Manzilni yashirish"
        },
        ["TooltipShowUrl"] = new()
        {
            [AppLanguage.English] = "Show URL",
            [AppLanguage.Russian] = "Показать URL",
            [AppLanguage.Uzbek] = "Manzilni ko'rsatish"
        },
        ["TooltipNewTab"] = new()
        {
            [AppLanguage.English] = "New Tab (Ctrl+T)",
            [AppLanguage.Russian] = "Новая вкладка (Ctrl+T)",
            [AppLanguage.Uzbek] = "Yangi varaq (Ctrl+T)"
        },
        ["TooltipRecentHistory"] = new()
        {
            [AppLanguage.English] = "Visited in the last 24 hours",
            [AppLanguage.Russian] = "Посещённые за последние 24 часа",
            [AppLanguage.Uzbek] = "So'nggi 24 soatda tashrif buyurilgan"
        },
        ["TooltipSplitScreen"] = new()
        {
            [AppLanguage.English] = "Split Screen (Side by Side)",
            [AppLanguage.Russian] = "Разделить экран (2 вкладки рядом)",
            [AppLanguage.Uzbek] = "Ekranni bo'lish (2 ta varaq yonma-yon)"
        },
        ["JoinWithLeftTab"] = new()
        {
            [AppLanguage.English] = "Join with left tab: {0}",
            [AppLanguage.Russian] = "Соединить с вкладкой слева: {0}",
            [AppLanguage.Uzbek] = "Chapdagi varaq bilan birlashtirish: {0}"
        },
        ["JoinWithRightTab"] = new()
        {
            [AppLanguage.English] = "Join with right tab: {0}",
            [AppLanguage.Russian] = "Соединить с вкладкой справа: {0}",
            [AppLanguage.Uzbek] = "O'ngdagi varaq bilan birlashtirish: {0}"
        },
        ["SeparateTabs"] = new()
        {
            [AppLanguage.English] = "Separate tabs (Ungroup)",
            [AppLanguage.Russian] = "Разъединить вкладки",
            [AppLanguage.Uzbek] = "Varaqlarni ajratish"
        },
        ["SplitWithTab"] = new()
        {
            [AppLanguage.English] = "Open in Split View",
            [AppLanguage.Russian] = "Открыть в режиме разделения",
            [AppLanguage.Uzbek] = "Bo'lingan ko'rinishda ochish"
        },
        ["FullScreenToast"] = new()
        {
            [AppLanguage.English] = "Press F11 or Esc to exit full screen",
            [AppLanguage.Russian] = "Нажмите F11 или Esc для выхода из полноэкранного режима",
            [AppLanguage.Uzbek] = "To'liq ekrandan chiqish uchun F11 yoki Esc tugmasini bosing"
        },

        // History Card
        ["History24hTitle"] = new()
        {
            [AppLanguage.English] = "Visited in the last 24 hours",
            [AppLanguage.Russian] = "Посещённые за последние 24 часа",
            [AppLanguage.Uzbek] = "So'nggi 24 soatda tashrif buyurilgan"
        },
        ["HistoryEmpty"] = new()
        {
            [AppLanguage.English] = "No recent history",
            [AppLanguage.Russian] = "История посещений пуста",
            [AppLanguage.Uzbek] = "Tashriflar tarixi bo'sh"
        },
        ["ClearHistory"] = new()
        {
            [AppLanguage.English] = "Clear",
            [AppLanguage.Russian] = "Очистить",
            [AppLanguage.Uzbek] = "Tozalash"
        },

        // Profiles
        ["ActiveProfile"] = new()
        {
            [AppLanguage.English] = "Active Profile",
            [AppLanguage.Russian] = "Активный профиль",
            [AppLanguage.Uzbek] = "Faol profil"
        },
        ["ActiveBadge"] = new()
        {
            [AppLanguage.English] = "ACTIVE",
            [AppLanguage.Russian] = "АКТИВНЫЙ",
            [AppLanguage.Uzbek] = "FAOL"
        },
        ["NewProfile"] = new()
        {
            [AppLanguage.English] = "New Profile",
            [AppLanguage.Russian] = "Новый профиль",
            [AppLanguage.Uzbek] = "Yangi profil"
        },
        ["ProfilesSectionTitle"] = new()
        {
            [AppLanguage.English] = "Local Profiles",
            [AppLanguage.Russian] = "Локальные профили",
            [AppLanguage.Uzbek] = "Mahalliy profillar"
        },
        ["ProfilesSectionSubtitle"] = new()
        {
            [AppLanguage.English] = "Switch or create isolated local profiles for work, personal, or private use. All data is saved persistently on your machine.",
            [AppLanguage.Russian] = "Переключайте или создавайте изолированные профили для работы или личного использования. Все данные сохраняются на вашем устройстве.",
            [AppLanguage.Uzbek] = "Ish yoki shaxsiy foydalanish uchun alohida profillarni yarating yoki almashtiring. Barcha ma'lumotlar qurilmangizda saqlanadi."
        },
        ["CreateProfileBtn"] = new()
        {
            [AppLanguage.English] = "Create New Profile",
            [AppLanguage.Russian] = "Создать новый профиль",
            [AppLanguage.Uzbek] = "Yangi profil yaratish"
        },
        ["CreateProfileTitle"] = new()
        {
            [AppLanguage.English] = "Create New Profile",
            [AppLanguage.Russian] = "Создание нового профиля",
            [AppLanguage.Uzbek] = "Yangi profil yaratish"
        },
        ["CreateProfileSubtitle"] = new()
        {
            [AppLanguage.English] = "Each profile keeps its own completely separate cookies, website logins, history, and home shortcuts.",
            [AppLanguage.Russian] = "Каждый профиль изолированно хранит свои куки, авторизации, историю и ярлыки главного экрана.",
            [AppLanguage.Uzbek] = "Har bir profil o'zining kuki, saytlarga kirish ma'lumotlari, tarixi va yorliqlarini alohida saqlaydi."
        },
        ["EditProfileTitle"] = new()
        {
            [AppLanguage.English] = "Edit Profile",
            [AppLanguage.Russian] = "Редактирование профиля",
            [AppLanguage.Uzbek] = "Profilni tahrirlash"
        },
        ["EditProfileSubtitle"] = new()
        {
            [AppLanguage.English] = "Customize your profile name and profile picture.",
            [AppLanguage.Russian] = "Настройте имя и аватарку вашего профиля.",
            [AppLanguage.Uzbek] = "Profilingiz nomi va rasmini sozlang."
        },
        ["ProfilePictureLabel"] = new()
        {
            [AppLanguage.English] = "Profile Picture",
            [AppLanguage.Russian] = "Фотография профиля",
            [AppLanguage.Uzbek] = "Profil rasmi"
        },
        ["UploadPhoto"] = new()
        {
            [AppLanguage.English] = "Upload Photo",
            [AppLanguage.Russian] = "Загрузить фото",
            [AppLanguage.Uzbek] = "Rasm yuklash"
        },
        ["Reset"] = new()
        {
            [AppLanguage.English] = "Reset",
            [AppLanguage.Russian] = "Сбросить",
            [AppLanguage.Uzbek] = "Qaytarish"
        },
        ["ProfileNameLabel"] = new()
        {
            [AppLanguage.English] = "Profile Name",
            [AppLanguage.Russian] = "Имя профиля",
            [AppLanguage.Uzbek] = "Profil nomi"
        },
        ["ChooseEmoji"] = new()
        {
            [AppLanguage.English] = "Or Choose Emoji Avatar",
            [AppLanguage.Russian] = "Или выберите эмодзи",
            [AppLanguage.Uzbek] = "Yoki emodzi tanlang"
        },
        ["CreatedOn"] = new()
        {
            [AppLanguage.English] = "Created {0} • 100% Isolated Data & Storage",
            [AppLanguage.Russian] = "Создан {0} • Изолированные данные",
            [AppLanguage.Uzbek] = "Yaratilgan {0} • Alohida xotira va ma'lumotlar"
        },

        // Settings
        ["Settings"] = new()
        {
            [AppLanguage.English] = "Settings",
            [AppLanguage.Russian] = "Настройки",
            [AppLanguage.Uzbek] = "Sozlamalar"
        },
        ["Back"] = new()
        {
            [AppLanguage.English] = "Back",
            [AppLanguage.Russian] = "Назад",
            [AppLanguage.Uzbek] = "Orqaga"
        },
        ["LanguageSectionTitle"] = new()
        {
            [AppLanguage.English] = "Application Language",
            [AppLanguage.Russian] = "Язык интерфейса",
            [AppLanguage.Uzbek] = "Ilova tili"
        },
        ["LanguageSectionSubtitle"] = new()
        {
            [AppLanguage.English] = "Choose your preferred interface language.",
            [AppLanguage.Russian] = "Выберите предпочитаемый язык интерфейса.",
            [AppLanguage.Uzbek] = "Ilova interfeysi tilini tanlang."
        },
        ["SearchEngineSectionTitle"] = new()
        {
            [AppLanguage.English] = "Default Search Engine",
            [AppLanguage.Russian] = "Поисковая система по умолчанию",
            [AppLanguage.Uzbek] = "Standart qidiruv tizimi"
        },
        ["SearchEngineSectionSubtitle"] = new()
        {
            [AppLanguage.English] = "Set your preferred search engine for the address bar and home screen.",
            [AppLanguage.Russian] = "Укажите поисковую систему для адресной строки и главного экрана.",
            [AppLanguage.Uzbek] = "Manzil qatori va bosh sahifa uchun qidiruv tizimini tanlang."
        },
        ["BrowserEngineSectionTitle"] = new()
        {
            [AppLanguage.English] = "Browser Engine",
            [AppLanguage.Russian] = "Движок браузера",
            [AppLanguage.Uzbek] = "Brauzer dvigateli"
        },
        ["BrowserEngineSectionSubtitle"] = new()
        {
            [AppLanguage.English] = "Switch the underlying web rendering technology in real time.",
            [AppLanguage.Russian] = "Переключение технологии рендеринга веб-страниц в реальном времени.",
            [AppLanguage.Uzbek] = "Veb-sahifalarni ko'rsatish texnologiyasini real vaqtda almashtirish."
        },
        ["SiteDataSectionTitle"] = new()
        {
            [AppLanguage.English] = "Site Data & LocalStorage",
            [AppLanguage.Russian] = "Данные сайтов и LocalStorage",
            [AppLanguage.Uzbek] = "Sayt ma'lumotlari va LocalStorage"
        },
        ["SiteDataSectionSubtitle"] = new()
        {
            [AppLanguage.English] = "Manage persistent website storage, HTML5 LocalStorage, IndexedDB, and cached files.",
            [AppLanguage.Russian] = "Управление сохранёнными данными веб-сайтов, LocalStorage, IndexedDB и кэшем.",
            [AppLanguage.Uzbek] = "Veb-saytlarning saqlangan ma'lumotlari, LocalStorage, IndexedDB va keshni boshqarish."
        },
        ["ClearSiteDataCardTitle"] = new()
        {
            [AppLanguage.English] = "Clear Website LocalStorage & Site Data",
            [AppLanguage.Russian] = "Очистить LocalStorage и данные сайтов",
            [AppLanguage.Uzbek] = "LocalStorage va saytlar ma'lumotlarini tozalash"
        },
        ["ClearSiteDataCardSubtitle"] = new()
        {
            [AppLanguage.English] = "Deletes all websites' localStorage, IndexedDB, WebSQL, and cache without affecting Glance browser settings.",
            [AppLanguage.Russian] = "Удаляет localStorage, базы IndexedDB и кэш сайтов без изменения настроек браузера Glance.",
            [AppLanguage.Uzbek] = "Glance brauzeri sozlamalariga ta'sir qilmasdan barcha saytlarning localStorage, IndexedDB va keshini tozalaydi."
        },
        ["ClearSiteStorageBtn"] = new()
        {
            [AppLanguage.English] = "Clear Storage",
            [AppLanguage.Russian] = "Очистить хранилище",
            [AppLanguage.Uzbek] = "Xotirani tozalash"
        },
        ["AntiCensorshipTitle"] = new()
        {
            [AppLanguage.English] = "Anti-Censorship (DPI Bypass)",
            [AppLanguage.Russian] = "Обход блокировок (DPI Bypass)",
            [AppLanguage.Uzbek] = "Blokirovkadan o'tish (DPI Bypass)"
        },
        ["AntiCensorshipSubtitle"] = new()
        {
            [AppLanguage.English] = "Built-in SOCKS5 packet desynchronization is permanently active 24/7. All web traffic and DNS queries are automatically unblocked.",
            [AppLanguage.Russian] = "Встроенная рассинхронизация пакетов SOCKS5 активна круглосуточно. Весь веб-трафик и DNS-запросы разблокируются автоматически.",
            [AppLanguage.Uzbek] = "O'rnatilgan SOCKS5 paketlar desinxronizatsiyasi doimiy faol. Barcha veb-trafik va DNS so'rovlari avtomatik blokdan chiqariladi."
        },

        // Modals & General Actions
        ["CloseGlanceTitle"] = new()
        {
            [AppLanguage.English] = "Close Glance?",
            [AppLanguage.Russian] = "Закрыть Glance?",
            [AppLanguage.Uzbek] = "Glance'ni yopasizmi?"
        },
        ["CloseGlanceText"] = new()
        {
            [AppLanguage.English] = "Closing the last tab will close the browser application. Are you sure you want to exit?",
            [AppLanguage.Russian] = "Закрытие последней вкладки приведет к выходу из браузера. Вы уверены, что хотите выйти?",
            [AppLanguage.Uzbek] = "Oxirgi varaqni yopish brauzerdan chiqishga olib keladi. Rostdan ham chiqmoqchimisiz?"
        },
        ["AddShortcutTitle"] = new()
        {
            [AppLanguage.English] = "Add Shortcut",
            [AppLanguage.Russian] = "Добавить ярлык",
            [AppLanguage.Uzbek] = "Yorliq qo'shish"
        },
        ["EditShortcutTitle"] = new()
        {
            [AppLanguage.English] = "Edit Shortcut",
            [AppLanguage.Russian] = "Изменить ярлык",
            [AppLanguage.Uzbek] = "Yorliqni tahrirlash"
        },
        ["ShortcutSubtitle"] = new()
        {
            [AppLanguage.English] = "Pin a website to your Glance home screen for quick 1-click access.",
            [AppLanguage.Russian] = "Закрепите сайт на главном экране Glance для быстрого доступа в 1 клик.",
            [AppLanguage.Uzbek] = "1 marta bosish orqali kirish uchun saytni Glance bosh sahifasiga mahkamlang."
        },
        ["ClearSiteStorageModalTitle"] = new()
        {
            [AppLanguage.English] = "Clear Site LocalStorage?",
            [AppLanguage.Russian] = "Очистить хранилище сайтов?",
            [AppLanguage.Uzbek] = "Saytlar xotirasini tozalash?"
        },
        ["ClearSiteStorageModalText"] = new()
        {
            [AppLanguage.English] = "This will delete all website LocalStorage, IndexedDB databases, and cached site files across all websites. Your Glance browser preferences will remain saved.",
            [AppLanguage.Russian] = "Это удалит все данные LocalStorage, базы IndexedDB и кэшированные файлы сайтов. Ваши настройки браузера Glance останутся сохранены.",
            [AppLanguage.Uzbek] = "Bu barcha saytlarning LocalStorage, IndexedDB va kesh fayllarini o'chirib tashlaydi. Glance brauzeri sozlamalari saqlanib qoladi."
        },
        ["Cancel"] = new()
        {
            [AppLanguage.English] = "Cancel",
            [AppLanguage.Russian] = "Отмена",
            [AppLanguage.Uzbek] = "Bekor qilish"
        },
        ["Exit"] = new()
        {
            [AppLanguage.English] = "Exit",
            [AppLanguage.Russian] = "Выйти",
            [AppLanguage.Uzbek] = "Chiqish"
        },
        ["Save"] = new()
        {
            [AppLanguage.English] = "Save",
            [AppLanguage.Russian] = "Сохранить",
            [AppLanguage.Uzbek] = "Saqlash"
        },
        ["Add"] = new()
        {
            [AppLanguage.English] = "Add",
            [AppLanguage.Russian] = "Добавить",
            [AppLanguage.Uzbek] = "Qo'shish"
        },
        ["Create"] = new()
        {
            [AppLanguage.English] = "Create",
            [AppLanguage.Russian] = "Создать",
            [AppLanguage.Uzbek] = "Yaratish"
        },
        ["Switch"] = new()
        {
            [AppLanguage.English] = "Switch",
            [AppLanguage.Russian] = "Переключить",
            [AppLanguage.Uzbek] = "O'tish"
        },
        ["Edit"] = new()
        {
            [AppLanguage.English] = "Edit",
            [AppLanguage.Russian] = "Изменить",
            [AppLanguage.Uzbek] = "Tahrirlash"
        },
        ["Delete"] = new()
        {
            [AppLanguage.English] = "Delete",
            [AppLanguage.Russian] = "Удалить",
            [AppLanguage.Uzbek] = "O'chirish"
        },
        ["ClearAll"] = new()
        {
            [AppLanguage.English] = "Clear All",
            [AppLanguage.Russian] = "Очистить всё",
            [AppLanguage.Uzbek] = "Barchasini tozalash"
        },
        ["ShortcutName"] = new()
        {
            [AppLanguage.English] = "Name",
            [AppLanguage.Russian] = "Название",
            [AppLanguage.Uzbek] = "Nomi"
        },
        ["ShortcutUrl"] = new()
        {
            [AppLanguage.English] = "URL",
            [AppLanguage.Russian] = "Ссылка",
            [AppLanguage.Uzbek] = "Havola"
        },

        // Toasts
        ["ProfileCreated"] = new()
        {
            [AppLanguage.English] = "Profile '{0}' created!",
            [AppLanguage.Russian] = "Профиль '{0}' создан!",
            [AppLanguage.Uzbek] = "'{0}' profili yaratildi!"
        },
        ["ProfileUpdated"] = new()
        {
            [AppLanguage.English] = "Profile '{0}' updated!",
            [AppLanguage.Russian] = "Профиль '{0}' обновлён!",
            [AppLanguage.Uzbek] = "'{0}' profili yangilandi!"
        },
        ["ProfileDeleted"] = new()
        {
            [AppLanguage.English] = "Profile deleted",
            [AppLanguage.Russian] = "Профиль удалён",
            [AppLanguage.Uzbek] = "Profil o'chirildi"
        },
        ["StorageCleared"] = new()
        {
            [AppLanguage.English] = "Website site data & storage cleared!",
            [AppLanguage.Russian] = "Данные сайтов и хранилище очищены!",
            [AppLanguage.Uzbek] = "Saytlar ma'lumotlari va xotirasi tozalandi!"
        }
    };

    static LocalizationService()
    {
        var settings = SettingsService.Load();
        _currentLanguage = settings.Language;
    }

    public static AppLanguage CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            if (_currentLanguage != value)
            {
                _currentLanguage = value;
                var settings = SettingsService.Load();
                settings.Language = value;
                SettingsService.Save(settings);
                LanguageChanged?.Invoke();
            }
        }
    }

    public static string Get(string key, params object[] args)
    {
        if (Strings.TryGetValue(key, out var langDict))
        {
            if (langDict.TryGetValue(_currentLanguage, out string? val))
            {
                return args.Length > 0 ? string.Format(CultureInfo.InvariantCulture, val, args) : val;
            }
            if (langDict.TryGetValue(AppLanguage.English, out string? defVal))
            {
                return args.Length > 0 ? string.Format(CultureInfo.InvariantCulture, defVal, args) : defVal;
            }
        }

        return key;
    }
}
