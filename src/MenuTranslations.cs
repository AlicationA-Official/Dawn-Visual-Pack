namespace DawnVisualPack
{
    internal sealed partial class MenuText
    {
        // Diagnostic messages originate in shared components, including the preloader.
        // Translate the panel copy only. Keep logs and their machine-readable tokens intact.
        const string ReportRows = @"正在采样，约 10 秒后显示主视图统计|Sampling the main view for 10 s|Mesure de la vue principale sur 10 s|Сбор данных за 10 с
当前未检测到主视图的原版云通道|No native clouds in main view|Pas de nuages natifs en vue principale|Штатные облака не обнаружены
游戏帧间隔|Frame time|Temps par image|Время кадра
整帧 GPU|GPU frame|Image GPU|Кадр GPU
无数据|No data|Aucune donnée|Нет данных
中位|Median|Médiane|Медиана
毫秒/次|ms/call|ms/appel|мс/вызов
毫秒|ms|ms|мс
云色|Colour|Couleur|Цвет
雾霭|Haze|Brume|Дымка
深度|Depth|Profondeur|Глубина
步进|March|Marche|Трассировка
步长|Step|Pas|Шаг
合成|Composite|Composition|Сведение
整图云影|Global shadows|Ombres globales|Общие тени
局部云影|Local shadows|Ombres locales|Местные тени
录制|record|enregistrement|запись
 米| m| m| м
本次拂晓最近的警告和错误（最多 20 条）|Recent Dawn warnings and errors (max 20)|Alertes et erreurs Dawn (20 max.)|Предупреждения и ошибки Dawn (до 20)
早期测试版|Early Access|Accès anticipé|Ранний доступ
云性能|Cloud stats|Statistiques des nuages|Статистика облаков
未采样|Not sampled|Non mesuré|Нет замеров
渲染总开关 |Renderer |Rendu |Рендер 
总开关 |Master |Activation |Включено 
纯美化 |Effects |Effets |Эффекты 
天气 |Weather |Météo |Погода 
凝结尾迹 |Contrails |Traînées |Следы 
超分 |SR |SR |SR 
游戏 |Game |Jeu |Игра 
未收到启动记录，请检查下方组件和 BepInEx 日志。|No startup record. Check components and BepInEx log.|Aucun démarrage enregistré. Vérifiez les fichiers et le journal BepInEx.|Нет записи запуска. Проверьте файлы и журнал BepInEx.
预加载器与美化包版本不匹配，已跳过扩展。|Preloader version mismatch.|Version du préchargeur incompatible.|Несовместимая версия загрузчика.
预加载器  |Preloader  |Préchargeur  |Загрузчик  
已运行 · |Started · |Démarré · |Запущен · 
启动时已关闭，重新开启后请重启游戏。|Disabled at startup. Restart after enabling.|Désactivé au lancement. Redémarrez après activation.|Отключено при запуске. После включения перезапустите игру.
需要 DirectX 12 图形模式。|DirectX 12 required.|DirectX 12 requis.|Требуется DirectX 12.
渲染扩展已加载。|Renderer loaded. |Rendu chargé. |Рендер загружен. 
已选择 30、40 系社区兼容模型。|RTX 30/40 community model.|Modèle communautaire RTX 30/40.|Модель сообщества RTX 30/40.
已选择 50 系原签名模型。|RTX 50 signed model.|Modèle signé RTX 50.|Подписанная модель RTX 50.
云层运动与轮廓保护|Cloud motion and edges|Mouvement et contours|Облака и контуры
设置已更改，重启后生效。|Restart to apply changes.|Redémarrez pour appliquer.|Перезапустите для применения.
渲染总开关已关闭。|Rendering extensions off.|Extensions de rendu désactivées.|Расширения рендера отключены.
请勾选超分辨率、神经渲染或帧生成。|Select upscaling, neural rendering or frame generation.|Activez la mise à l’échelle, le rendu neuronal ou la génération d’images.|Выберите масштабирование, нейрорендеринг или генерацию кадров.
本次未启用。确认组件与总开关后重启游戏。|Inactive. Check files and master switch, then restart.|Inactif. Vérifiez les fichiers et l’activation puis redémarrez.|Неактивно. Проверьте файлы и настройки, затем перезапустите игру.
此版渲染桥接需要 NVIDIA 显卡|NVIDIA GPU required|GPU NVIDIA requis|Нужна видеокарта NVIDIA
30 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、50% 分辨率|30 · Experimental community model, Light 50% recommended|30 · Modèle expérimental, Léger 50 % conseillé|30 · Экспериментальная модель, рекомендуется лёгкая 50%
40 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、65% 分辨率|40 · Experimental community model, Light 65% recommended|40 · Modèle expérimental, Léger 65 % conseillé|40 · Экспериментальная модель, рекомендуется лёгкая 65%
50 系 · 支持原签名神经渲染模型|50 · Signed model supported|50 · Modèle signé pris en charge|50 · Поддерживается подписанная модель
未识别为 GeForce RTX 30、40 或 50 系，请核对显卡型号|Check GPU model (RTX 30/40/50)|Vérifiez le GPU (RTX 30/40/50)|Проверьте видеокарту (RTX 30/40/50)
显卡  |GPU  |GPU  |GPU  
图形接口  |API  |API  |API  
，请使用 DirectX 12 启动|, launch with DX12|, lancez en DX12|, запустите с DX12
帧生成支持情况以任务内运行状态为准|Verify frame generation in flight|Vérifiez la génération d’images en vol|Проверьте генерацию кадров в полёте
本次无法使用渲染增强|Rendering extensions unavailable|Extensions indisponibles|Расширения недоступны
正在后台校验渲染组件…|Checking components…|Vérification…|Проверка…
渲染组件校验通过|Components verified|Composants vérifiés|Проверено компонентов
版本不符或文件损坏|Wrong version or damaged|Version incorrecte ou fichier endommagé|Неверная версия или повреждение
无读取权限|Read denied|Lecture refusée|Нет доступа
缺失|Missing|Absent|Нет файла
校验失败|Check failed|Échec|Ошибка проверки
检查已取消|Cancelled|Annulé|Отменено
共用|Shared|Commun|Общее
渲染扩展不可用|Renderer unavailable|Rendu indisponible|Рендер недоступен
不可用| unavailable| indisponible| недоступно
请将完整分享包解压到游戏根目录，核对以上路径后重启游戏。|Extract the full package into the game folder and restart.|Extrayez le pack complet dans le dossier du jeu et redémarrez.|Распакуйте полный архив в папку игры и перезапустите её.
正在等待主相机画面|Waiting for camera|Attente de la caméra|Ожидание камеры
等待游戏主相机输入|Waiting for camera|Attente de la caméra|Ожидание камеры
等待 DX12 渲染输入|Waiting for DX12|Attente de DX12|Ожидание DX12
等待主视图云层|Waiting for clouds|Attente des nuages|Ожидание облаков
直接矢量|Direct vectors|Vecteurs directs|Прямые векторы
原版云估算|Native cloud estimate|Estimation des nuages natifs|Оценка штатных облаков
已提交|Submitted|Envoyées|Отправлено
跳过|Skipped|Ignorées|Пропущено
超分关闭|SR off|SR désactivé|SR выкл.
原生抗锯齿|Native AA|AA natif|Нативное сглаживание
超分辨率|Upscaling|Mise à l’échelle|Масштабирование
质量|Quality|Qualité|Качество
平衡|Balanced|Équilibré|Баланс
性能|Performance|Performance|Скорость
已处理|Processed|Traitées|Обработано
已启用，等待倍率统计|Waiting for multiplier|Attente du multiplicateur|Ожидание множителя
上个周期运行 |Last interval ×|Dernière période ×|Прошлый период ×
上个周期有中断|Interrupted|Interrompu|Прервано
上个周期未运行|Inactive|Inactif|Неактивно
本次已执行|Executed|Exécuté|Выполнено
库已加载，等待执行记录|Loaded, awaiting execution|Chargé, en attente|Загружено, ожидание
库已加载，等待运行记录|Loaded, awaiting activity|Chargé, en attente|Загружено, ожидание
未加载|Not loaded|Non chargé|Не загружено
夜视中，暂停增强|Paused in night vision|Pause en vision nocturne|Пауза с ПНВ
夜视暂停|Night vision pause|Pause de nuit|Пауза с ПНВ
已暂停|Paused|En pause|Пауза
已关闭|Off|Désactivé|Выкл.
关闭|Off|Désactivé|Выкл.
神经渲染|Neural rendering|Rendu neuronal|Нейрорендеринг
帧生成|Frame generation|Génération d’images|Генерация кадров
上个统计周期|Last interval|Dernière période|Прошлый период
平均帧时间|Mean frame time|Temps moyen|Среднее время кадра
最长帧时间|Worst frame|Temps maximal|Максимальное время кадра
低帧率|low|minimum|минимум
秒，插帧前|s, before FG|s, avant génération|с, до генерации
超过|Over|Plus de|Свыше
帧/秒|FPS|IPS|FPS
 帧| frames| images| кадр.
 次|×|×|×
 倍|×|×|×";
        const string ChoiceRows = @"Neural/Model|High quality,Light|Haute qualité,Léger|Высокое качество,Лёгкая
Neural/Quality|Performance,Balanced,Quality,Native AA|Performance,Équilibré,Qualité,AA natif|Скорость,Баланс,Качество,Нативное сглаживание
Effects/CinematicLook|Atmospheric,Realistic,Tactical|Atmosphérique,Réaliste,Tactique|Атмосферный,Реалистичный,Тактический
QoL/NightVisionLook|Green phosphor,White phosphor,Fusion|Phosphore vert,Phosphore blanc,Fusion|Зелёный люминофор,Белый люминофор,Комбинированный
Weather/SeedMode|Random,Mission,Fixed|Aléatoire,Mission,Fixe|Случайное,Из миссии,Фиксированное
Weather/Quality|Low,Medium,High,Ultra,Custom|Basse,Moyenne,Haute,Ultra,Personnalisée|Низкое,Среднее,Высокое,Ультра,Своё
Weather/NativeCloudEdges|Stock,Fine,Ultra,Compatibility,Balanced|Par défaut,Fin,Ultra,Compatibilité,Équilibré|Штатно,Высокое,Ультра,Совместимость,Баланс
Weather/NativeCloudMarch|Stock,Balanced,Performance|Par défaut,Équilibré,Performance|Штатно,Баланс,Скорость
Weather/OceanReflectionQuality|Performance,Balanced,Fine|Performance,Équilibré,Fin|Скорость,Баланс,Высокое
Hangar/HangarListStyle|Stock,Compact grid,Rank sidebar|Par défaut,Grille compacte,Volet par rang|Штатный,Сетка,По рангам
Hangar/WeaponPickerStyle|Compact popup,Full browser|Fenêtre compacte,Liste complète|Компактный,Полный
Hangar/WeaponSlots|Stock bar,Bar and markers,Markers first|Barre seule,Barre et repères,Repères prioritaires|Штатная панель,Панель и метки,Приоритет меток
Hangar/PylonLabels|Beside aircraft,Near pylons|À côté de l’avion,Près des pylônes|По бокам самолёта,У пилонов
Weather/WeatherCommand|None,Resume mission weather,Regenerate clouds,Clear,Scattered cumulus,Overcast,Steady rain,Thunderstorm,Sea fog,Passing front|Aucune,Reprendre la météo,Recréer les nuages,Ciel clair,Cumulus épars,Couvert,Pluie continue,Orage,Brume de mer,Passage de front|Нет,Погода миссии,Обновить облака,Ясно,Переменная облачность,Пасмурно,Затяжной дождь,Гроза,Морской туман,Прохождение фронта";
        // Chinese key or stable config path, EN / FR / RU labels, optional help in the same order.
        const string TextRows = @"常规|General|Général|Общие
天气控制与风场|Weather and wind|Météo et vent|Погода и ветер
体积云与性能诊断|Clouds and performance|Nuages et performances|Облака и производительность
天空与大气|Sky and atmosphere|Ciel et atmosphère|Небо и атмосфера
降水与海洋|Precipitation and ocean|Précipitations et océan|Осадки и океан
环境美化|Environment|Environnement|Окружение
飞行特效|Flight effects|Effets de vol|Эффекты полёта
电影效果与夜视仪|Cinematic effects and night vision|Effets cinéma et vision nocturne|Киноэффекты и ночное видение
地形网格与平视显示|Terrain grid and HUD|Grille du relief et HUD|Сетка рельефа и ИЛС
神经渲染与帧生成|Neural rendering and frame generation|Rendu neuronal et génération d’images|Нейрорендеринг и генерация кадров
机库|Hangar|Hangar|Ангар
General/Language|Language|Langue|Язык|F1 menu language. Changes immediately.|Langue du menu F1. Effet immédiat.|Язык меню F1. Изменяется сразу.
General/Enabled|Enable Dawn|Activer Dawn|Включить Dawn|Disable visual and weather modules. Settings stay available.|Désactive les effets et la météo. Les réglages restent accessibles.|Отключает эффекты и погоду. Настройки остаются доступны.
General/Presets|Quality presets|Préréglages|Пресеты качества|Applies once to clouds, reflections, FFT and ground detail. Keeps cloud mode and DLSS/XeSS. Performance disables FFT.|Ajuste nuages, reflets, FFT et détails au sol sans changer de mode de nuages ni DLSS/XeSS. Performance coupe la FFT.|Меняет облака, отражения, FFT и детализацию. Сохраняет режим облаков и DLSS/XeSS. Быстрый режим отключает FFT.
General/Tools|Dawn 0.2.0 Early Access|Dawn 0.2.0 · Accès anticipé|Dawn 0.2.0 · Ранний доступ|Export a local report to BepInEx or back up and reset all Dawn options except language.|Exporter un rapport local dans BepInEx ou sauvegarder et réinitialiser Dawn sauf la langue.|Сохранить отчёт в BepInEx или создать копию и сбросить настройки Dawn, кроме языка.
Neural/Enabled|Rendering extensions|Extensions de rendu|Расширения рендеринга|Master switch for DLSS, neural rendering and XeSS. Requires DX12.|Active DLSS, rendu neuronal et XeSS. Nécessite DX12.|Общий переключатель DLSS, нейрорендеринга и XeSS. Нужен DX12.
Neural/Render|DLSS 5 neural rendering|Rendu neuronal DLSS 5|Нейрорендеринг DLSS 5|High GPU cost. RTX 30/40 use an unsigned community model, RTX 50 a signed model.|Coûteux. Modèle communautaire non signé sur RTX 30/40, signé sur RTX 50.|Высокая нагрузка. На RTX 30/40 модель сообщества без подписи, на RTX 50 подписанная.
Neural/Model|Neural model|Modèle neuronal|Нейромодель|Light uses less VRAM.|Le modèle léger consomme moins de mémoire vidéo.|Лёгкая модель экономит видеопамять.
Neural/Strength|Neural strength (%)|Intensité neuronale (%)|Сила обработки (%)|Blend the model output with the original frame.|Mélange le rendu et l’image d’origine.|Смешивает результат модели с исходным кадром.
Neural/Colour|Model colour influence (%)|Influence sur les couleurs (%)|Влияние на цвет (%)|Lower to retain weather colours.|Réduire pour préserver les couleurs météo.|Уменьшите для сохранения цветов погоды.
Neural/Scale|Model resolution (%)|Résolution du modèle (%)|Разрешение модели (%)|Relative to the frame before upscaling. Lower is faster.|Par rapport à l’image avant mise à l’échelle. Réduire pour accélérer.|Доля размера до масштабирования. Ниже — быстрее.
Neural/Quality|Upscaling mode|Mode de mise à l’échelle|Режим масштабирования|Requires DLSS upscaling.|Nécessite la mise à l’échelle DLSS.|Требует масштабирования DLSS.
Neural/Generate|XeSS frame generation|Génération d’images XeSS|Генерация кадров XeSS|Generate frames using depth and motion vectors.|Utilise profondeur et vecteurs de mouvement.|Использует глубину и векторы движения.
Neural/Upscale|DLSS super resolution|Super résolution DLSS|Сверхразрешение DLSS|Works independently of neural rendering and frame generation.|Indépendant du rendu neuronal et de la génération d’images.|Работает независимо от нейрорендеринга и генерации кадров.
Neural/Multiplier|Frame multiplier|Multiplicateur d’images|Множитель кадров|Requires frame generation.|Nécessite la génération d’images.|Требует генерации кадров.
Neural/Hud|Protect HUD|Protéger le HUD|Защита ИЛС|Preserve instrument edges.|Préserve les contours des instruments.|Сохраняет контуры индикаторов.
Neural/Cockpit|Native cockpit resolution|Résolution native du cockpit|Исходное разрешение кабины|Keep cockpit instruments sharp.|Conserve la netteté des instruments.|Сохраняет чёткость приборов.
Neural/PauseNight|Pause during night vision|Pause en vision nocturne|Пауза с ПНВ|Suspend rendering enhancements with night vision.|Suspend les effets de rendu en vision nocturne.|Приостанавливает улучшения при включении ПНВ.
Neural/Rates|Show FPS and multiplier|Afficher IPS et multiplicateur|Показать FPS и множитель|Display reported frame rates.|Affiche les fréquences mesurées.|Показывает частоту кадров.
Neural/DetailedLog|Verbose rendering log|Journal de rendu détaillé|Подробный журнал|For troubleshooting only.|Pour le dépannage.|Для диагностики.
Neural/CloudMotion|Cloud motion and silhouettes|Mouvement et contours|Движение облаков и контуры|Protect aircraft edges in the main DX12 view with native clouds.|Protège les contours en vue principale DX12 avec nuages natifs.|Защищает контуры самолёта при штатных облаках в основном виде DX12.
Neural/Status|Session status|État de la session|Состояние сеанса|Check GPU and rendering components.|Vérifie le GPU et les composants de rendu.|Проверка видеокарты и компонентов.
Weather/Enabled|Enable weather|Activer la météo|Включить погоду|Turns on Dawn weather, clouds, ocean and sky.|Active la météo, les nuages, l’océan et le ciel de Dawn.|Включает погоду, облака, океан и небо Dawn.
Weather/LowSpecClouds|Lightweight clouds|Nuages légers|Облегчённые облака|Off uses native volumetric clouds.|Désactivé pour les nuages volumétriques natifs.|Выключите для штатных объёмных облаков.
Weather/SunShaftsEnabled|Sun shafts|Rayons de soleil|Солнечные лучи|Uses native cloud occlusion.|Utilise l’occultation des nuages natifs.|Учитывает затенение штатными облаками.
Weather/SkyPhenomenaEnabled|Night sky effects|Ciel nocturne|Эффекты ночного неба
Weather/AtmosphericHaze|Atmospheric haze|Brume atmosphérique|Атмосферная дымка
Weather/CloudFuzz|Light cloud edge softness|Bords des nuages légers|Мягкость краёв лёгких облаков
Weather/DarkNightsEnabled|Darker nights|Nuits plus sombres|Более тёмные ночи
Weather/RainVisualsEnabled|Rain streaks|Traînées de pluie|Струи дождя
Weather/RainDensity|Rain density|Densité de pluie|Плотность дождя
Weather/RainAtmosphereEnabled|Rain mist and dimming|Brume et assombrissement|Туман и затемнение в дождь
Weather/RainAudioEnabled|Rain and thunder audio|Pluie et tonnerre|Звуки дождя и грома
Weather/LightningEnabled|Lightning and cloud flashes|Éclairs et flashs|Молнии и вспышки
Weather/ReducedFlashes|Hide flashes, keep thunder|Masquer les flashs, garder le tonnerre|Скрыть вспышки, оставить гром
Weather/CanopyRainEnabled|Canopy droplets|Gouttes sur la verrière|Капли на фонаре
Weather/CanopyShaderEnabled|Canopy rain streaks|Ruissellement sur la verrière|Потёки на фонаре
Weather/TerrainRainEnabled|Wet ground|Sol mouillé|Мокрая земля
Weather/TerrainSnowEnabled|Ground snow|Neige au sol|Снег на земле
Weather/TerrainDetailEnabled|Terrain detail|Détails du terrain|Детализация рельефа
Weather/OceanWavesEnabled|Waves and whitecaps|Vagues et écume|Волны и гребни|Required for enhanced ocean lighting and FFT.|Requis pour l’éclairage de l’océan et la FFT.|Нужно для освещения океана и FFT.
Weather/OceanInteractionsEnabled|Wakes and downwash|Sillage et souffle des rotors|Кильватер и поток винта
Weather/SeaSprayEnabled|Sea spray|Embruns|Морские брызги
Weather/OceanLightingEnabled|Ocean lighting|Éclairage de l’océan|Освещение океана|Requires waves and whitecaps.|Nécessite vagues et écume.|Требует волн и гребней.
Weather/OceanSkyEnabled|Sky and cloud reflections|Reflets du ciel et des nuages|Отражения неба и облаков|Requires ocean lighting. Uses an approximate sky reflection.|Nécessite l’éclairage de l’océan. Reflet approximatif du ciel.|Нужно освещение океана. Использует приближённое отражение неба.
Weather/OceanReflection|Reflection strength|Intensité des reflets|Сила отражений
Weather/OceanSun|Sun glint|Reflet solaire|Солнечные блики
Weather/OceanRoughness|Surface roughness|Rugosité de la surface|Шероховатость воды
Weather/OceanColour|Water colour contrast|Contraste de l’eau|Контраст цвета воды
Weather/OceanReflectionQuality|Reflection quality|Qualité des reflets|Качество отражений|Higher resolution and refresh rate cost more GPU time.|Une résolution et une fréquence élevées sollicitent le GPU.|Чем выше разрешение и частота обновления, тем выше нагрузка.
Weather/OceanSaturation|Water saturation|Saturation de l’eau|Насыщенность воды
Weather/OceanScale|Wave spacing|Espacement des vagues|Расстояние между волнами
Weather/OceanRipples|Ripple strength|Intensité des rides|Сила ряби
Weather/OceanFoam|Whitecap coverage|Couverture d’écume|Площадь пены
Weather/OceanFftEnabled|FFT waves|Vagues FFT|Волны FFT|Requires waves and ocean lighting. Adds CPU and texture upload cost near the sea.|Nécessite vagues et éclairage. Charge CPU et transfert de textures accrus en vol rasant.|Требует волн и освещения. У воды растут нагрузка на ЦП и объём передачи текстур.
Weather/OceanStormGain|Storm wave multiplier|Vagues d’orage (×)|Множитель штормовых волн|FFT storm height only. 1× keeps baseline height.|Hauteur FFT par orage. 1× conserve la hauteur normale.|Высота FFT в грозу. 1× сохраняет обычную высоту.
Weather/TapeMoves|Weather progression|Évolution météo|Смена погоды|Host only. Each round lasts 120–300 s of mission time, regardless of camera position.|Hôte uniquement. Cycles de 120 à 300 s de mission, indépendants de la caméra.|Только хост. Цикл длится 120–300 с времени миссии независимо от камеры.
Weather/Pace|Transition speed|Vitesse de transition|Скорость перехода|Host only. From 1 (slow) to 6 (fast). Does not change round duration.|Hôte uniquement. De 1 (lent) à 6 (rapide), sans modifier la durée des cycles.|Только хост. От 1 (медленно) до 6 (быстро). Длительность цикла сохраняется.
Weather/WindVariability|Wind variability|Variabilité du vent|Изменчивость ветра
Weather/TurbulenceMultiplier|Turbulence multiplier|Multiplicateur de turbulence|Множитель турбулентности
Weather/MinConditions|Minimum cloud cover|Couverture minimale|Минимальная облачность
Weather/MaxConditions|Maximum cloud cover|Couverture maximale|Максимальная облачность
Weather/SeedMode|Weather seed (host)|Graine météo (hôte)|Сценарий погоды (хост)
Weather/FixedSeed|Fixed seed (host)|Graine fixe (hôte)|Зерно генератора (хост)
Weather/Quality|Lightweight cloud quality|Qualité des nuages légers|Качество лёгких облаков|Ultra is costly. Sets sampling, resolution and temporal updates.|Ultra est coûteux. Ajuste échantillons, résolution et mises à jour temporelles.|Ультра требует больше ресурсов. Меняет шаги, разрешение и обновление.
Weather/CloudHalfResolution|Half resolution|Demi-résolution|Половинное разрешение
Weather/CloudTemporalUpdate|Temporal updates|Mise à jour temporelle|Временное накопление
Weather/CloudSteps|Cloud ray steps|Pas de calcul des nuages|Шаги расчёта облаков
Weather/CloudFarSteps|Distant cloud steps|Pas des nuages lointains|Шаги дальних облаков
Immersion/Enabled|Enable visual effects|Activer les effets visuels|Включить визуальные эффекты
Immersion/AirfieldLightsEnabled|Airfield lights|Feux d’aérodrome|Огни аэродрома
Immersion/CityLightsEnabled|City lights|Éclairage urbain|Огни города
Immersion/ContrailsEnabled|Contrails|Traînées de condensation|Конденсационные следы|Jets and powered missiles in cold, moist air at altitude. Requires visual effects.|Avions à réaction et missiles en propulsion dans l’air froid et humide en altitude. Requiert les effets visuels.|За самолётами и ракетами с работающим двигателем в холодном влажном воздухе. Нужны визуальные эффекты.
Immersion/VapourEnabled|Transonic vapour cone|Cône de condensation|Конус конденсации
Immersion/ConeBrightness|Cone brightness|Luminosité du cône|Яркость конуса
Immersion/ConeDensity|Cone density|Densité du cône|Плотность конуса
Immersion/ConeSoftness|Cone softness|Douceur du cône|Мягкость конуса
Immersion/WingtipEnabled|Wingtip vortices|Tourbillons marginaux|Концевые вихри
Immersion/WingtipHighG|High-G vortex boost|Renfort sous forte accélération|Усиление при перегрузке
Immersion/WingtipDensity|Vortex density|Densité des tourbillons|Плотность вихрей
Immersion/WingtipWidth|Vortex width|Largeur des tourbillons|Ширина вихрей
Immersion/WingtipLife|Vortex lifetime (s)|Durée des tourbillons (s)|Время жизни вихрей (с)
Immersion/SkyOpticsEnabled|Halos, rainbows and meteors|Halos, arcs-en-ciel et météores|Гало, радуга и метеоры
Immersion/DustWakeEnabled|Low flight dust|Poussière en vol rasant|Пыль при низком полёте
Immersion/ForestVariationEnabled|Forest variation|Variété des forêts|Разнообразие лесов
Immersion/UnderbrushEnabled|Undergrowth|Sous-bois|Подлесок
Effects/CinematicEnabled|Colour grading|Étalonnage des couleurs|Цветокоррекция
Effects/CinematicLook|Colour style|Style de couleur|Стиль цветокоррекции
Effects/CinematicStrength|Grading strength|Intensité de l’étalonnage|Сила цветокоррекции
Effects/CinematicBloom|Bloom|Halo lumineux|Свечение
Effects/CinematicVignette|Vignette|Vignettage|Виньетка
Effects/CinematicGrain|Film grain|Grain argentique|Зернистость
QoL/NightVisionLook|Night vision|Vision nocturne|Ночное видение
Hangar/Enabled|Enable hangar UI|Activer l’interface du hangar|Интерфейс ангара
Hangar/HangarListStyle|Aircraft list|Liste des appareils|Список самолётов
Hangar/WeaponPicker|Weapon selector|Sélecteur d’armes|Выбор вооружения
Hangar/WeaponPickerStyle|Weapon selector layout|Disposition du sélecteur|Вид списка вооружения
Hangar/WeaponSlots|Weapon bar and pylons|Barre d’armes et pylônes|Панель оружия и пилоны
Hangar/PylonLabels|Pylon label position|Position des étiquettes|Положение меток пилонов
HUD/MissileLines|Missile guidance lines|Lignes de guidage des missiles|Линии наведения ракет
Autopilot/CinematicCamera|Cinematic camera|Caméra cinéma|Кинокамера
TerrainGrid/Enabled|Terrain grid|Grille du relief|Сетка рельефа
TerrainGrid/Opacity|Grid opacity|Opacité de la grille|Непрозрачность сетки
TerrainGrid/Glow|Line glow|Halo des lignes|Свечение линий
TerrainGrid/RadiusKm|Scan radius (km)|Rayon de balayage (km)|Радиус обзора (км)
TerrainGrid/RidgeOutline|Ridge outlines|Contours des crêtes|Контуры хребтов
TerrainGrid/LineWidth|Line width|Épaisseur des lignes|Толщина линий
TerrainGrid/Colour|Grid colour|Couleur de la grille|Цвет сетки
TerrainGrid/ToggleKey|Toggle key|Touche de bascule|Клавиша переключения|Enter a single key such as K or Space. F1 and Esc are reserved.|Saisir une touche comme K ou Space. F1 et Échap sont réservées.|Введите одну клавишу, например K или Space. F1 и Esc зарезервированы.
Weather/WeatherCommand|Weather action|Commande météo|Сменить погоду|Host only, during a mission. Resume mission weather to exit manual control.|Hôte en mission uniquement. Reprendre la météo pour quitter le mode manuel.|Только для хоста в миссии. Верните погоду миссии для выхода из ручного режима.
Weather/NativeCloudEdges|Native cloud edge quality|Bords des nuages natifs|Края штатных облаков|Ultra costs more. Compatibility disables cloud depth and local haze.|Ultra est coûteux. Compatibilité coupe profondeur et brume locale.|Ультра повышает нагрузку. Совместимость отключает глубину облаков и местную дымку.
Weather/NativeCloudMarch|Native cloud ray steps|Pas des nuages natifs|Шаги штатных облаков|Performance reduces distant samples.|Performance réduit les échantillons lointains.|Быстрый режим упрощает дальние облака.
Weather/NativeCloudShadow|Cloud shadow updates|Actualisation des ombres|Обновление теней облаков|Reduce full shadow map checks in stable weather.|Réduit les contrôles des ombres par temps stable.|Реже проверять карту теней при стабильной погоде.
Weather/CloudLighting|Cloud lighting|Éclairage des nuages|Освещение облаков|Reduce bright tops and deepen shadows on native clouds.|Atténue les sommets et renforce les ombres des nuages natifs.|Приглушает вершины и углубляет тени штатных облаков.
Weather/CloudRelief|Cloud volume|Relief des nuages|Объём облаков|Adjust native cloud shape and erosion.|Ajuste la forme et l’érosion des nuages natifs.|Меняет профиль и края штатных облаков.
Weather/RegionalClouds|Regional cloud gaps|Éclaircies locales|Локальные просветы|Automatic weather only.|Météo automatique uniquement.|Только автоматическая погода.
Weather/SkyScattering|Sky scattering|Diffusion atmosphérique|Рассеяние света|Native clouds. Adjusts sky and solar glow with altitude. Set to zero to disable.|Nuages natifs. Ajuste ciel et halo solaire selon l’altitude. Zéro désactive.|Штатные облака. Меняет небо и ореол солнца с высотой. Ноль отключает.
Weather/DistanceHaze|Aerial perspective|Perspective atmosphérique|Воздушная перспектива
Weather/NativeCloudDiagnostics|Cloud profiling|Mesure des performances|Диагностика облаков|Ten-second samples. Disable after testing to save resources.|Mesure sur dix secondes. Désactiver après le test.|Выборки по 10 секунд. Для экономии ресурсов отключите после теста.
Weather/NativeCloudReport|Cloud performance|Performances des nuages|Статистика облаков
Weather/ShaftStrength|Shaft intensity|Intensité des rayons|Яркость лучей
Weather/ShaftReach|Shaft reach|Portée des rayons|Длина лучей
Weather/ShaftSoftness|Shaft softness|Douceur des rayons|Мягкость лучей
Weather/ShaftOcclusion|Cloud occlusion|Occultation par les nuages|Затенение лучей
Weather/CloudShadowsEnabled|Lightweight cloud shadows|Ombres des nuages légers|Тени лёгких облаков
Immersion/WorldDetailEnabled|Nearby ground detail|Détails au sol proches|Детали вблизи|Requires visual effects. Adds shrubs, rocks and fallen trees.|Requiert les effets visuels. Ajoute arbustes, rochers et arbres tombés.|Требует визуальных эффектов. Добавляет кусты, камни и упавшие деревья.
性能|Performance|Performance|Скорость
均衡|Balanced|Équilibré|Баланс
画质|Quality|Qualité|Качество
导出诊断|Export report|Exporter|Отчёт
恢复默认|Reset all|Réinitialiser|Сбросить
确认全部重置|Confirm reset|Confirmer|Подтвердить
将备份并重置全部拂晓设置。6 秒后取消。|Back up and reset all Dawn settings except language? Expires in 6 s.|Sauvegarder et réinitialiser Dawn sauf la langue ? Annulation dans 6 s.|Сохранить копию и сбросить Dawn, кроме языка? Отмена через 6 с.
操作失败，请检查文件权限。|Operation failed. Check permissions. |Échec. Vérifiez les droits d’accès. |Ошибка. Проверьте права доступа. 
已恢复默认，重启后全部生效。原配置备份在 config 文件夹。|Defaults restored. Restart to finish. Backup in config.|Réglages réinitialisés. Redémarrez. Copie dans config.|Настройки сброшены. Перезапустите игру. Копия в config.
已保存至 BepInEx/|Saved to BepInEx/|Enregistré dans BepInEx/|Сохранено в BepInEx/
已应用|Applied · |Appliqué · |Применено · 
档，可继续微调。|. Adjust as needed.|. Ajustez si besoin.|. Можно настроить вручную.
诊断已关闭|Profiling off|Mesure désactivée|Диагностика выключена
等待任务内的原版体积云|Waiting for native clouds|En attente des nuages natifs|Ожидание штатных облаков
录入单键|Bind a key|Associer une touche|Назначить клавишу
（重新录入）| (rebind)| (modifier)| (изменить)
等待按键（点击取消）|Press a key (click to cancel)|Appuyez sur une touche (clic pour annuler)|Нажмите клавишу (щелчок для отмены)
清除|Clear|Effacer|Убрать
保存键名|Save key|Enregistrer|Сохранить
请输入一个键名，例如 K、F8 或 Space。|Enter K, F8 or Space, for example.|Exemples de touches — K, F8, Space.|Примеры клавиш — K, F8, Space.
未绑定，可输入键名|Unbound. Enter a key name.|Saisissez une touche.|Введите имя клавиши.
已绑定 |Bound to |Touche |Клавиша 
重新检查|Recheck|Revérifier|Проверить
已复制|Copied|Copié|Скопировано
复制诊断信息|Copy diagnostics|Copier le diagnostic|Копировать отчёт
 重启游戏后生效。| Restart required.| Redémarrage requis.| Нужен перезапуск.
仅限低配体积云。|Lightweight clouds only.|Nuages légers uniquement.|Только для лёгких облаков.
需要开启海浪与海面光影。|Requires waves and ocean lighting.|Nécessite les vagues et l’éclairage de l’océan.|Требует волн и освещения океана.
需要开启太阳光束。|Requires sun shafts.|Nécessite les rayons de soleil.|Требует солнечных лучей.
需要开启纯美化总开关。|Requires visual effects.|Nécessite les effets visuels.|Требует визуальных эффектов.
需要开启机库美化。|Requires hangar UI.|Nécessite l’interface du hangar.|Требует интерфейса ангара.";
    }
}
