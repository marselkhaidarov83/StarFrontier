using System;

internal static class StartingPathStoryText
{
    internal const string RangerReceptionImage = "UI/starting_path_e02_reception";
    internal const string FirstDeliveryImage = "UI/starting_path_e03_handover";
    private const string RangerJournalImage = "UI/starting_path_e02_journal";
    private const string NewYearMemoryImage = "UI/starting_path_e02_memory";
    private const string RangerHangarImage = "UI/starting_path_e02_hangar";
    private const string RangerSuppliesImage = "UI/starting_path_e02_supplies";

    internal enum HistoryScene { None, Prosperity, UnknownForces, War, FirstSector }

    internal readonly struct StoryLine
    {
        public readonly string Speaker;
        public readonly string Body;
        public readonly string FactionImage;
        public readonly string SpriteResource;
        public readonly HistoryScene History;

        public StoryLine(string speaker, string body, string factionImage = null, HistoryScene history = HistoryScene.None, string spriteResource = null)
        {
            Speaker = speaker;
            Body = body;
            FactionImage = factionImage;
            SpriteResource = spriteResource;
            History = history;
        }
    }

    public static StoryLine[] Pages(StartingPathStoryCue cue, string playerName) => cue switch
    {
        StartingPathStoryCue.Awakening => new StoryLine[]
        {
            new StoryLine(null, "Новый год…\n\nПомню, что до полуночи оставалось совсем немного.\n\nА потом… ничего.\n\nПочему так холодно? Где я?",
                spriteResource: "UI/starting_path_frozen_cockpit"),
            new StoryLine(null, "Космос?! Что происходит? Как я здесь оказался?\n\nНе узнаю ни одной планеты… Это точно не Солнечная система.\n\nТак. Нужно успокоиться и разобраться",
                spriteResource: "UI/starting_path_cockpit_space"),
            new StoryLine(null, "Похоже, я нахожусь внутри какого-то космического корабля.\n\nНичего не понимаю в этих обозначениях.\n\nПопробую разобраться с управлением",
                spriteResource: "UI/starting_path_cockpit_controls"),
            new StoryLine(null, "Должен быть какой-то бортовой журнал...",
                spriteResource: "UI/starting_path_cockpit_journal"),
        },
        StartingPathStoryCue.AfterOpeningJournal => new StoryLine[]
        {
            new StoryLine(null, "Ничего не понятно, но надо разобраться...\n\nХотя бы с управлением",
                spriteResource: "UI/starting_path_cockpit_yoke"),
        },
        StartingPathStoryCue.FlightPracticeComplete => new StoryLine[]
        {
            new StoryLine(null, "Уже лучше. По крайней мере, теперь я могу управлять этой штукой",
                spriteResource: "UI/starting_path_cockpit_flight"),
        },
        StartingPathStoryCue.FirstSignal => new StoryLine[]
        {
            new StoryLine(null, "Входящий сигнал...\n\nКто-то пытается со мной связаться! Не понимаю ни слова. Но, кажется, сигнал повторяется.\n\nВозможно, мне пытаются помочь",
                spriteResource: "UI/starting_path_cockpit_signal"),
        },
        StartingPathStoryCue.StationSighted => new StoryLine[]
        {
            new StoryLine(null, "Это что, космическая станция?\n\nЗначит, здесь кто-то живёт.\n\nДругих вариантов у меня всё равно нет. Нужно лететь туда",
                spriteResource: "UI/starting_path_cockpit_ranger_station"),
        },
        StartingPathStoryCue.FirstContact => new StoryLine[]
        {
            new StoryLine("Представитель базы", "⟡ · ╳ — ╎ ╎ · ⟡", spriteResource: RangerReceptionImage),
            new StoryLine(null, "Простите… Я совершенно не понимаю, что вы говорите. Вы знаете, где находится Земля?",
                spriteResource: RangerReceptionImage),
        },
        StartingPathStoryCue.Translation => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Теперь вы меня понимаете?\n\nОтлично.\n\n" +
                "Не волнуйтесь, процедура безопасна. Теперь вы способны понимать наш язык, читать и разговаривать на нём.\n\n" +
                "Добро пожаловать на рейнджерскую станцию", spriteResource: RangerReceptionImage),
            new StoryLine("Представитель базы", "Мы получили сигнал с вашего корабля. Признаться, удивлён, что эта развалина вообще способна летать.\n\n" +
                "Кто вы и откуда прибыли?", spriteResource: RangerReceptionImage),
            new StoryLine(null, "Я почти ничего не помню. Только Землю… И то, что приближался Новый год.",
                spriteResource: NewYearMemoryImage),
            new StoryLine("Представитель базы", "Земля?\n\nСтранное название для планеты. В доступных каталогах ничего похожего.\n\n" +
                "Я думаю, вместе мы сможем разобрать, а для начала предлагаю познакомиться.\n\nКак к вам обращаться?",
                spriteResource: RangerReceptionImage),
        },
        StartingPathStoryCue.ShipJournal => new StoryLine[]
        {
            new StoryLine("Представитель базы", $"{playerName}, приятно познакомиться. Теперь давайте о вашем корабле.\n\n" +
                "Это действительно рейнджерский корабль, но его регистрационный номер отсутствует в нашей базе. Навигационный журнал повреждён. Удалось восстановить только одну запись.",
                spriteResource: RangerJournalImage),
            new StoryLine("Бортовой журнал", StartingPathState.JournalEntry + "\n" + StartingPathState.JournalUnknownRoute,
                spriteResource: RangerJournalImage),
            new StoryLine(null, "Новый год… Значит, я не ошибся.", spriteResource: NewYearMemoryImage),
            new StoryLine("Представитель базы", "Мы сохраним копию журнала. Возможно, позже наши учёные восстановят остальные данные.",
                spriteResource: RangerJournalImage),
            new StoryLine("Представитель базы", "Чтобы продолжить наше знакомство, я расскажу немного о нас.\n\n" +
                "Мы рейнджеры. Мы не армия, хотя нередко сражаемся бок о бок с военными.\n" +
                "Мы независимые пилоты. Исследуем космос, торгуем, выполняем контракты, защищаем мирные корабли. При этом каждый рейнджер сам выбирает свой путь.\n\n" +
                "Если хотите выжить и найти Землю, это хорошее начало", spriteResource: RangerReceptionImage),
            new StoryLine("Представитель базы", "На вашем корабле далеко не улетите. Ремонт обойдётся дороже самого корпуса.\n\n" +
                "У нас есть исправные корабли для начинающих рейнджеров. Один из них может стать вашим.\n\n" +
                "А старый оставьте нам взамен, попробуем разобраться в его происхождении",
                spriteResource: "UI/starting_path_e02_damaged_ship"),
        },
        StartingPathStoryCue.ShipGranted => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Мы подготовили для вас оборудование для первых самостоятельных вылетов. Кроме того, выделим немного кредитов и алмазов.\n\n" +
                "Кредиты — основное средство расчётов, на них покупают товары, оборудование, топливо и оплачивают ремонт.\n\n" +
                "Алмазы тоже средство расчётов, но они встречаются реже и гораздо ценнее.\n\n" +
                "Дальше придётся зарабатывать самостоятельно", spriteResource: RangerSuppliesImage),
            new StoryLine("Представитель базы", "Пойдёмте в ангар. Установите орудие.\n\nНикогда не отправляйтесь в незнакомую систему без возможности защитить себя",
                spriteResource: RangerHangarImage),
        },
        StartingPathStoryCue.ShipEquipped => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Отлично, теперь ваш корабль укомплектован.\n\nПойдемте в приемную станции. Продолжим разговор",
                spriteResource: RangerHangarImage),
        },
        StartingPathStoryCue.FirstAssignment => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Вам повезло оказаться именно здесь. Это единственный сектор, куда никогда не вторгались наши враги. Никто не знает почему. За его пределами всё иначе: остальная галактика под контролем враждебных сил.\n\n" +
                "Но пока научитесь летать, зарабатывать и сражаться", spriteResource: RangerReceptionImage),
            new StoryLine("Представитель базы", "На одной из наших планет ждут груз запасных частей. Доставьте его, получите оплату и познакомьтесь с местными.\n\nПосмотрим, на что вы способны",
                spriteResource: FirstDeliveryImage),
        },
        StartingPathStoryCue.FirstCargoLoaded => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Груз уже в вашем трюме. Координаты планеты переданы в навигационную систему.\n\n" +
                "Доставьте запасные части и получите оплату. Здесь вам ничего не угрожает.\n\n" +
                "Удачного полёта, рейнджер!", spriteResource: "UI/starting_path_e03_cargo"),
        },
        StartingPathStoryCue.FirstMissionList => new StoryLine[]
        {
            new StoryLine("Подсказка", "Вы всегда можете посмотреть свои миссии в специальном списке рядом с бортовым журналом",
                spriteResource: "UI/starting_path_e03_missions"),
        },
        StartingPathStoryCue.FirstPlanet => new StoryLine[]
        {
            new StoryLine(null, "Города, транспорт, люди, которые куда-то спешат. Всё такое непривычное и одновременно знакомое. Интересно, насколько далеко я от Земли?",
                spriteResource: "UI/starting_path_e03_arrival"),
            new StoryLine("Представитель планеты", "Отлично, мы уже заждались.\n\n" +
                "Без них пришлось бы остановить часть оборудования. Вот ваше вознаграждение.\n\n" +
                "Благодарю за доставку!", spriteResource: FirstDeliveryImage),
        },
        StartingPathStoryCue.FirstPayment => new StoryLine[]
        {
            new StoryLine(null, "Мои первые заработанные кредиты. Похоже, я действительно начинаю новую жизнь.",
                spriteResource: "UI/starting_path_e03_payment"),
        },
        StartingPathStoryCue.MarketAdvice => new StoryLine[]
        {
            new StoryLine("Представитель планеты", (string.IsNullOrWhiteSpace(playerName) ? "Давайте" : playerName + ", давайте") +
                " я расскажу, как вы ещё можете заработать.\n\nСегодня на рынке у нас очень дешёвое продовольствие.\n\n" +
                "Вы можете купить его у нас и продать в соседней системе гораздо дороже.",
                spriteResource: "UI/starting_path_e04_buy"),
        },
        StartingPathStoryCue.TradeFuelAdvice => new StoryLine[]
        {
            new StoryLine("Представитель планеты", "Перед отправлением проверьте запас топлива.\n\n" +
                "Внутри системы можете летать свободно, но для галактического перехода потребуется топливо",
                spriteResource: "UI/starting_path_e04_refuel"),
        },
        StartingPathStoryCue.FirstDeparture => new StoryLine[]
        {
            new StoryLine(null, "У меня есть корабль, деньги и товар.\n\n" +
                "Совсем недавно я не понимал, где нахожусь, а теперь собираюсь лететь к другой звезде.\n\n" +
                "Может быть, там знают о Земле?\n\n" +
                "Давай-ка посмотрим на карту галактики", spriteResource: "UI/starting_path_e04_chart"),
        },
        StartingPathStoryCue.GalaxyMap => new StoryLine[]
        {
            new StoryLine(null, "Целая галактика…\n\nИ это только небольшая её часть, по которой я могу путешествовать.\n\n" +
                "Неужели нигде не знают о Земле? Надо продолжать поиски", spriteResource: "UI/starting_path_e04_chart"),
        },
        StartingPathStoryCue.FirstJump => new StoryLine[]
        {
            new StoryLine(null, "Невероятно.\n\nЯ только что перелетел от одной звезды к другой.\n\n" +
                "Если бы я мог рассказать об этом кому-нибудь на Земле…", spriteResource: "UI/starting_path_e04_arrival"),
        },
        StartingPathStoryCue.TradePlanets => new StoryLine[]
        {
            new StoryLine(null, "Давай посмотрим, какие здесь планеты", spriteResource: "UI/starting_path_e04_arrival"),
        },
        StartingPathStoryCue.TradeSaleArrival => new StoryLine[]
        {
            new StoryLine(null, "Первый перелёт позади, и груз цел. На Доме Первопроходцев сказали, что здесь за продовольствие дают больше. Пора заглянуть на рынок Земной Обители и проверить.",
                spriteResource: "UI/starting_path_e04_sell"),
        },
        StartingPathStoryCue.TradeEpisodeEnding => new StoryLine[]
        {
            new StoryLine(null, "Получается, я могу зарабатывать и на доставке, и на торговле.\n\n" +
                "Если изучить цены на разных планетах, можно неплохо разбогатеть и купить себе просто шикарный корабль",
                spriteResource: "UI/starting_path_e04_profit"),
        },
        StartingPathStoryCue.TradeProfit => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Поздравляем с первым межзвёздным перелётом.\n\n" +
                "В вашей системе есть объект, который необходимо обнаружить и обследовать. Мы передали приблизительные координаты.\n\n" +
                "Это разведывательная операция. Угрозы никакой нет - вы справитесь",
                spriteResource: "UI/starting_path_e05_signal"),
        },
        StartingPathStoryCue.ReconBriefing => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Один из торговых кораблей зарегистрировал необычный сигнал в отдалённой части системы. После взлёта выберите миссию «Неизвестный объект» в списке миссий, чтобы проложить курс. Сканер сработает, когда вы приблизитесь к аппарату."),
        },
        StartingPathStoryCue.ReconObject => new StoryLine[]
        {
            new StoryLine(null, "Странная штука… Похоже, она находится здесь очень давно. Интересно, кто её построил?"),
        },
        StartingPathStoryCue.ReconDataReceived => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Данные получены. Хорошая работа.\n\n" +
                "Этот аппарат не принадлежит нашей цивилизации. Подобные объекты иногда находят в галактике. Некоторые появились задолго до первых межзвёздных путешествий наших предков.\n\n" +
                "Передадим данные учёным. Возвращайтесь на планету за наградой",
                spriteResource: "UI/starting_path_e05_report"),
        },
        StartingPathStoryCue.ReconReturnFlight => new StoryLine[]
        {
            new StoryLine(null, "Значит, даже они не знают всего об этой галактике. Возможно, и мой корабль связан с чем-то, чего они пока не понимают"),
        },
        StartingPathStoryCue.ReconReport => new StoryLine[]
        {
            new StoryLine("Связь с базой", "За пределами нашего сектора вам придётся сражаться.\n\nВ вашей системе находится учебный беспилотный корабль. Мы активируем его, чтобы познакомить вас с боевыми возможностями корабля.\n\nВы должны научиться справляться самостоятельно.",
                spriteResource: "UI/starting_path_e06_briefing"),
        },
        StartingPathStoryCue.TrainingBriefing => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Наши инженеры создали тренировочные корабли на основе данных о реальных противниках.\n\nБеспилотник способен двигаться, преследовать цель и вести ответный огонь. Полученные повреждения будут реальными.\n\nЛучше научиться сражаться здесь, чем совершить ошибку за пределами безопасного сектора",
                spriteResource: "UI/starting_path_e06_briefing"),
        },
        StartingPathStoryCue.TrainingApproach => new StoryLine[]
        {
            new StoryLine(null, "Следите за состоянием щита и корпуса. Пока щит держится, он защищает ваш корабль. Не рассчитывайте, что щит восстановится сам. Если корпус получит повреждения, после боя потребуется ремонт"),
        },
        StartingPathStoryCue.TrainingActivated => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Оружие открывает огонь автоматически, когда ему назначена цель и противник в пределах дальности стрельбы.\n\nТренировочная цель активирована. Теперь всё зависит от вас. Удачи!",
                spriteResource: "UI/starting_path_e06_activation"),
        },
        StartingPathStoryCue.TrainingStepAdvice => new StoryLine[]
        {
            new StoryLine("Подсказка", "Если не уверены в битве, действуйте пошагово",
                spriteResource: "UI/starting_path_e06_tactics"),
        },
        StartingPathStoryCue.TrainingShieldDown => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Щит противника разрушен. Теперь попадания наносят урон непосредственно корпусу."),
        },
        StartingPathStoryCue.TrainingVictory => new StoryLine[]
        {
            new StoryLine("Победа", "Получилось! Я действительно справился.\n\nЕщё недавно я даже не знал, как управлять кораблём",
                spriteResource: "UI/starting_path_e06_victory"),
            new StoryLine("Связь с базой", "Поздравляем, рейнджер.\n\nНо уничтожение противника — только половина работы. Посмотрите, что осталось после него.\n\nМногие рейнджеры зарабатывают благодаря трофеям",
                spriteResource: "UI/starting_path_e06_victory"),
            new StoryLine("Связь с базой", "Для сбора предметов в космосе используется захват.\n\nСледите за свободным местом в грузовом отсеке",
                spriteResource: "UI/starting_path_e06_salvage"),
        },
        StartingPathStoryCue.TrainingAbort => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Останавливаем тренировку. Ваш корабль получил слишком серьёзные повреждения. Для того и существуют тренировочные бои. Мы восстановим корабль. Попробуйте ещё раз.",
                spriteResource: "UI/starting_path_e06_abort"),
        },
        StartingPathStoryCue.TrophyRecovered => new StoryLine[]
        {
            new StoryLine("Связь с базой", "Проверьте состояние корабля. Отправляйтесь на ближайшую обитаемую планету.\n\nОтремонтируйте корабль и посмотрите, сколько стоят полученные трофеи.\n\nВозможно, вы уже сможете позволить себе что-нибудь получше",
                spriteResource: "UI/starting_path_e06_return"),
        },
        StartingPathStoryCue.ServiceAdvice => new StoryLine[]
        {
            new StoryLine(null, "Корабль немного потрепало. Зато теперь у меня есть трофеи.\n\nИнтересно, насколько более мощным я смогу его сделать?",
                spriteResource: "UI/starting_path_e07_service"),
            new StoryLine("Представитель планеты", "Всегда оставляйте часть заработанных кредитов на ремонт и топливо. Деньги нужны не только для покупки оборудования, но и для поддержания корабля в рабочем состоянии",
                spriteResource: "UI/starting_path_e07_service"),
        },
        StartingPathStoryCue.UpgradeAdvice => new StoryLine[]
        {
            new StoryLine("Представитель планеты", string.Join("\n\n",
                "Ненужное оборудование можно продать, а полезное оставить для собственного корабля. Прежде чем продавать, смотрите на характеристики",
                "Уровень оборудования — далеко не единственное, на что стоит обращать внимание. Сравнивайте характеристики, качество и стоимость. Самое дорогое не всегда самое подходящее",
                "Судя по вашему счёту, вы уже можете позволить себе первое улучшение. Что важнее: скорость, защита, огневая мощь? Решать вам"),
                spriteResource: "UI/starting_path_e07_market"),
        },
        StartingPathStoryCue.UpgradePurchased => new StoryLine[]
        {
            new StoryLine("Представитель планеты", "Давайте теперь установим его, попутно отремонтировав корабль",
                spriteResource: "UI/starting_path_e07_install"),
        },
        StartingPathStoryCue.UpgradeInstalled => new StoryLine[]
        {
            new StoryLine(null, "Вот теперь это действительно мой корабль. И ведь это только начало. Интересно, какие корабли и технологии существуют в других секторах?",
                spriteResource: "UI/starting_path_e07_ready"),
            new StoryLine("Связь с базой", "Вы умеете путешествовать между системами, зарабатывать, сражаться и обслуживать корабль. Возвращайтесь на нашу станцию. Пришло время рассказать вам, что находится за пределами нашего сектора.\n\nВернитесь в систему Рубежный узел и состыкуйтесь с базой рейнджеров Пост Первопроходцев.",
                spriteResource: "UI/starting_path_e08_signal"),
        },
        StartingPathStoryCue.ReturnBriefing => new StoryLine[]
        {
            new StoryLine("Представитель базы", "С возвращением, рейнджер.\n\nКогда вы впервые прибыли к нам, вы даже не понимали нашего языка. А теперь самостоятельно путешествуете между звёздами, зарабатываете и сражаетесь.\n\nПришло время рассказать вам, что происходит в галактике.",
                spriteResource: RangerReceptionImage),
            new StoryLine("Эпоха процветания", "Цивилизация свободно путешествовала по галактике, заселяла планеты, строила станции, развивала торговлю и науку.", history: HistoryScene.Prosperity),
            new StoryLine("Неизвестные силы", "Затем в галактике появились неизвестные силы.", history: HistoryScene.UnknownForces),
            new StoryLine("Война", "Мы потеряли системы. Станции были разрушены, торговля между мирами прекратилась.", history: HistoryScene.War),
            new StoryLine("Первый сектор", "Первый сектор остался единственным безопасным. Причина его неприкосновенности неизвестна.\n\nМы не отказались от остальных миров. Военные и рейнджеры продолжают борьбу. Наша цель — вернуть галактику.", history: HistoryScene.FirstSector),
            new StoryLine("Древние", "Нам противостоят три силы — Древние, ИИ и Заражённые.\n\nДревние — самая загадочная из них. Их технологии далеко опережают наши. Даже лучшие учёные до сих пор не могут сказать, откуда пришли Древние и чего они добиваются.", "enemy_ancients_L01_01"),
            new StoryLine("ИИ", "Целые флотилии этих машин действуют как единый механизм. Они не знают пощады. Все наши попытки договориться с ними провалились.", "enemy_ai_L01_01"),
            new StoryLine("Заражённые", "Присмотритесь к этому кораблю. Знакомые очертания корпуса едва угадываются. Мы до сих пор не знаем, что за заражение так исказило его облик.", "enemy_infected_L01_01"),
            new StoryLine("Представитель базы", "Не пытайтесь победить всех сразу. Развивайтесь постепенно.", "ally_ranger_L10_01"),
            new StoryLine(null, "Но если первый сектор безопасен, почему вы не останетесь здесь?",
                spriteResource: "UI/starting_path_e08_worlds"),
            new StoryLine("Представитель базы", "Потому что галактика — наш дом. За пределами сектора остались наши планеты, станции и целые миры. Мы не собираемся отказываться от них. Никто не знает, почему враги обходят нас стороной.",
                spriteResource: "UI/starting_path_e08_worlds"),
        },
        StartingPathStoryCue.SectorBriefing => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Галактика разделена на десять секторов. Чем дальше вы продвигаетесь, тем сильнее противники. Освобождайте звёздные системы, защищайте их от повторных вторжений и развивайте цивилизацию.\n\nЧтобы продвинуться дальше, необходимо обеспечить безопасность уже открытых систем и получить карту следующего сектора.",
                spriteResource: "UI/starting_path_e08_sectors"),
            new StoryLine("Представитель базы", "А это наш подарок — Карта второго сектора. Обычно такие карты стоят немалых денег, но вы прошли подготовку, поэтому эту получите бесплатно.\n\nСледующие карты придётся приобретать самостоятельно", spriteResource: "UI/starting_path_sector_02"),
        },
        StartingPathStoryCue.FreeFlight => new StoryLine[]
        {
            new StoryLine("Представитель базы", "Теперь вы можете покинуть безопасный сектор. Но не торопитесь.\n\nНастоящие враги опаснее тренировочного беспилотника. Можете сначала заработать больше денег, улучшить оборудование или приобрести другой корабль.\n\nНикто не заставляет вас отправляться туда прямо сейчас.\n\nВы рейнджер. А рейнджеры сами решают, куда им лететь",
                spriteResource: "UI/starting_path_e08_farewell"),
        },
        _ => Array.Empty<StoryLine>()
    };

    public static bool IsCaption(StartingPathStoryCue cue) => cue is
        StartingPathStoryCue.ReconObject or StartingPathStoryCue.ReconReturnFlight or StartingPathStoryCue.TrainingApproach or
        StartingPathStoryCue.TrainingShieldDown;
}
