using System;
using System.Collections.Generic;
using UnityEngine;

namespace Legacies.Interface
{
    public enum Language
    {
        English = 0,
        Polish = 1
    }

    /// <summary>
    /// Sprint 5 – the game's few lines of text in English and Polish. A small table instead of the Localization
    /// package: the game has ~40 strings and the language switches live from the Settings panel of the start menu.
    /// The choice is stored in PlayerPrefs. Every <see cref="LocalizedText"/> refreshes itself on <see cref="Changed"/>.
    /// </summary>
    public static class Localization
    {
        const string k_PrefKey = "legacies.language";

        static Language? s_Current;

        /// <summary>Raised after the language has been switched.</summary>
        public static event Action Changed;

        public static Language Current
        {
            get
            {
                if (s_Current == null) s_Current = (Language)Mathf.Clamp(PlayerPrefs.GetInt(k_PrefKey, (int)Language.English), 0, 1);
                return s_Current.Value;
            }
            set
            {
                if (s_Current == value) return;
                s_Current = value;
                PlayerPrefs.SetInt(k_PrefKey, (int)value);
                Changed?.Invoke();
            }
        }

        public static void Next() => Current = Current == Language.English ? Language.Polish : Language.English;

        public static bool Has(string key) => key != null && s_Table.ContainsKey(key);

        /// <summary>Text for <paramref name="key"/> in the current language (the key itself if it is unknown).</summary>
        public static string Get(string key) => Get(key, Current);

        public static string Get(string key, Language language)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (!s_Table.TryGetValue(key, out var e)) return key;
            return language == Language.Polish ? e.pl : e.en;
        }

        public static string Format(string key, params object[] args) => string.Format(Get(key), args);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Current = null;
            Changed = null;
        }

        // ------------------------------------------------------------------ the table

        static readonly Dictionary<string, (string en, string pl)> s_Table = new Dictionary<string, (string en, string pl)>
        {
            // Start menu (the title "LEGACIES OF THE SAND" is a name and is not translated)
            { "menu.subtitle", ("SANCTUARY OF THE COVENANT", "SANKTUARIUM PRZYMIERZA") },
            { "menu.epigraph", ("“Whoever lays a false seal upon the altar\nshall be pierced by the breath of the gods.”",
                                "„Kto złoży na ołtarzu fałszywą pieczęć,\ntego przeszyje oddech bogów.”") },
            { "menu.begin", ("BEGIN THE RITE", "ROZPOCZNIJ RYTUAŁ") },
            { "menu.settings", ("SETTINGS", "USTAWIENIA") },
            { "menu.leave", ("LEAVE THE TOMB", "OPUŚĆ GROBOWIEC") },
            { "menu.footer", ("POINT WITH THE RAY  ·  PULL THE TRIGGER", "WSKAŻ PROMIENIEM  ·  NACIŚNIJ SPUST") },

            // Settings
            { "settings.title", ("SETTINGS", "USTAWIENIA") },
            { "settings.turn", ("SNAP TURN  ·  {0}°", "OBRÓT SKOKOWY  ·  {0}°") },
            { "settings.vignette.on", ("COMFORT VIGNETTE  ·  ON", "WINIETA KOMFORTU  ·  WŁ.") },
            { "settings.vignette.off", ("COMFORT VIGNETTE  ·  OFF", "WINIETA KOMFORTU  ·  WYŁ.") },
            { "settings.language", ("LANGUAGE  ·  ENGLISH", "JĘZYK  ·  POLSKI") },
            { "settings.back", ("BACK", "WRÓĆ") },

            // Objective scroll – headers
            { "hud.header.new", ("A NEW TASK", "NOWE ZADANIE") },
            { "hud.header.altar", ("THE ALTAR AWAKENS", "OŁTARZ SIĘ BUDZI") },
            { "hud.header.mistake", ("A FALSE SEAL", "FAŁSZYWA PIECZĘĆ") },
            { "hud.header.warning", ("THE GODS GROW RESTLESS", "BOGOWIE TRACĄ CIERPLIWOŚĆ") },
            { "hud.header.appeased", ("THE GODS ARE APPEASED", "BOGOWIE ZOSTALI UŁAGODZENI") },
            { "hud.header.door", ("THE DOOR YIELDS", "DRZWI USTĘPUJĄ") },
            { "hud.header.covenant", ("THE COVENANT", "PRZYMIERZE") },
            { "hud.header.current", ("CURRENT TASK", "BIEŻĄCE ZADANIE") },
            { "hud.hint.scroll", ("Your scroll rests behind your right shoulder  ·  Y / F", "Zwój spoczywa za twoim prawym ramieniem  ·  Y / F") },
            { "hud.scroll.title", ("THE TASK", "ZADANIE") },
            { "hud.scroll.progress", ("Amulets laid on the altar:  {0} / 4", "Amulety złożone na ołtarzu:  {0} / 4") },

            // Objectives
            { "obj.start", ("Find the four amulets of the old Covenant hidden in the hall.",
                            "Odnajdź cztery amulety dawnego Przymierza ukryte w sali.") },
            { "obj.place", ("Lay the amulets on the altar in the order of the Covenant.",
                            "Złóż amulety na ołtarzu w porządku Przymierza.") },
            { "obj.mistake", ("The altar rejects the false seal. Seek the words of the priests.",
                              "Ołtarz odrzuca fałszywą pieczęć. Szukaj słów kapłanów.") },
            { "obj.warning", ("A god rests in a foreign place. Take the amulet back before the gods strike!",
                              "Bóg spoczywa nie na swoim miejscu. Zabierz amulet, zanim bogowie uderzą!") },
            { "obj.solved", ("The seal is broken. Find the Intermediary's Drawing.",
                             "Pieczęć pękła. Odnajdź Rysunek Pośrednika.") },
            { "obj.done", ("The Drawing is yours. The Covenant remembers your name.",
                           "Rysunek należy do ciebie. Przymierze pamięta twoje imię.") },

            // Ending (the title "LEGACIES OF THE SAND" is a name and is not translated)
            { "end.subtitle", ("The Covenant remembers your name.", "Przymierze pamięta twoje imię.") },
            { "end.thanks", ("THANK YOU FOR PLAYING", "DZIĘKUJEMY ZA GRĘ") },

            // Gods of the Covenant
            { "god.anubis", ("ANUBIS", "ANUBIS") },
            { "god.sekhmet", ("SEKHMET", "SACHMET") },
            { "god.set", ("SET", "SET") },
            { "god.sobek", ("SOBEK", "SOBEK") },
        };
    }
}
