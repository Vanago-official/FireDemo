namespace FireDemo.Core
{
    /// <summary>
    /// Назви звуків гри. Фіча просить звук за назвою (<see cref="ISoundPlayer"/>), а кліпи й параметри
    /// лежать у бібліотеці звуків модуля Audio. Нове значення додавай у кінець — номери зберігаються в ассеті.
    /// </summary>
    public enum SoundId
    {
        None = 0,

        // Вогонь
        FireLoop = 1,
        FireIgnite = 2,
        FireSizzle = 3,
        FireCrumble = 4,
        PlayerBurningLoop = 5,

        // Удари й руйнування
        GlassBreak = 10,
        WoodBreak = 11,
        AxeHit = 12,
        AxeSwing = 13,
        PunchSwing = 14,
        PunchHit = 15,
        BodyThud = 16,
        PropImpact = 17,
        PropImpactMetal = 18,
        GlassTinkle = 19,

        // Гравець
        Footstep = 30,
        FootstepWet = 31,
        ItemPickup = 32,
        Knockdown = 33,
        HeartbeatLoop = 34,

        // Світ
        DoorCreak = 40,
        DoorSlam = 41,
        SwitchClick = 42,

        // Вода й гасіння
        WaterSprayLoop = 50,
        PowderSprayLoop = 51,
        HoseLoop = 52,
        GeyserLoop = 53,
        CanisterBurst = 54,
        BucketSplash = 55,
        SandSplash = 56,
        WaterDrip = 57,
        Slip = 58,

        // Струм
        Zap = 60,
        ElectricHumLoop = 61,

        // Сценарій
        DroneBuzzLoop = 70,
        Explosion = 71,
        RubbleImpact = 72,

        // UI і фон
        UiClick = 80,
        UiHover = 81,
        RoundStart = 82,
        RoundEnd = 83,
        AmbientCityLoop = 84,

        // Діапазони нових фіч (кожна фіча додає свої значення лише у своєму діапазоні):
        // 200–219 Avatar/NPC-модель · 220–249 вступ (ракета, вибух, натовп) · 250–269 Rescue (NPC) ·
        // 270–299 Building (механіки поверхів) · 300–329 Mission (дах, шахеди, фінал) · 330–339 UI/музика.

        // Механіки поверхів (Building) — 270–299.
        LeverPull = 270,
        SprinklerLoop = 271,
        CeilingCollapse = 272,
        PlankPlace = 273,
        MedkitUse = 274,
        BeamCreak = 275,
        HitBlocked = 276,

        // Місія (дах, спуск, фінал) — 300–329.
        AllClearSiren = 300,
        TapeRewind = 301,
        TimerTick = 302,
        GameOverStinger = 303,
        CatMeow = 304,
        /// <summary>Свист ракети перед ударом на спуску (2D, гучно).</summary>
        MissileWhistle = 305,

        // Вступ (220–249)
        /// <summary>Гомін натовпу на вулиці до тривоги (петля).</summary>
        CrowdMurmurLoop = 220,

        // Голоси (Piper TTS, tools/audio/voices.py) — 340–379. Тексти — у docs/decisions.md («Репліки»).
        VoiceCrowdOmg = 340,
        VoiceCrowdScream = 341,
        VoiceNpcRefuse = 342,
        VoiceNpcHurt = 343,
        VoiceNpcFight = 344,
        VoiceRadioIntro = 350,
        VoiceRadioFloor2 = 351,
        VoiceRadioPowerCut = 352,
        VoiceRadioShaheds = 353,
        VoiceRadioHurry = 354,
        VoiceRadioAllClear = 355,
        VoiceRadioGameOver = 356,
        VoiceRadioCatFound = 357,
    }
}
