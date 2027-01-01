namespace DawnVisualPack
{
    internal sealed partial class MenuText
    {
        // Diagnostic messages originate in shared components, including the preloader.
        // Translate the panel copy only. Keep logs and their machine-readable tokens intact.
        const string ReportRows = @"正在采样，约 10 秒后显示主视图统计|Sampling the main view for 10 s|Mesure de la vue principale sur 10 s|Сбор данных за 10 с|주 화면 10초간 측정 중|メイン画面を10秒間計測中|Midiendo la vista principal durante 10 s
当前未检测到主视图的原版云通道|No native clouds in main view|Pas de nuages natifs en vue principale|Штатные облака не обнаружены|주 화면에 기본 구름 없음|メイン画面に標準の雲なし|Sin nubes nativas en la vista principal
游戏帧间隔|Frame time|Temps par image|Время кадра|프레임 시간|フレーム時間|Tiempo de fotograma
整帧 GPU|GPU frame|Image GPU|Кадр GPU|GPU 프레임|GPU フレーム|Fotograma GPU
无数据|No data|Aucune donnée|Нет данных|데이터 없음|データなし|Sin datos
中位|Median|Médiane|Медиана|중앙값|中央値|Mediana
毫秒/次|ms/call|ms/appel|мс/вызов|ms/호출|ms/回|ms/llamada
毫秒|ms|ms|мс|ms|ms|ms
云色|Colour|Couleur|Цвет|색상|カラー|Color
雾霭|Haze|Brume|Дымка|연무|かすみ|Bruma
深度|Depth|Profondeur|Глубина|깊이|深度|Profundidad
步进|March|Marche|Трассировка|광선 추적|レイマーチ|Marcha de rayos
步长|Step|Pas|Шаг|단계|ステップ|Paso
合成|Composite|Composition|Сведение|합성|合成|Composición
整图云影|Global shadows|Ombres globales|Общие тени|전역 그림자|全体の影|Sombras globales
局部云影|Local shadows|Ombres locales|Местные тени|지역 그림자|局所的な影|Sombras locales
录制|record|enregistrement|запись|기록|記録|registro
 米| m| m| м| m| m| m
本次拂晓最近的警告和错误（最多 20 条）|Recent Dawn warnings and errors (max 20)|Alertes et erreurs Dawn (20 max.)|Предупреждения и ошибки Dawn (до 20)|최근 Dawn 경고 및 오류 (최대 20개)|Dawn の最近の警告とエラー（最大20件）|Últimos avisos y errores de Dawn (máx. 20)
早期测试版|Early Access|Accès anticipé|Ранний доступ|얼리 액세스|早期アクセス|Acceso anticipado
云性能|Cloud stats|Statistiques des nuages|Статистика облаков|구름 통계|雲の統計|Estadísticas de nubes
未采样|Not sampled|Non mesuré|Нет замеров|측정 전|未計測|Sin medir
渲染总开关 |Renderer |Rendu |Рендер |렌더러 |レンダラー |Renderizador 
总开关 |Master |Activation |Включено |전체 |全体 |General 
纯美化 |Effects |Effets |Эффекты |효과 |効果 |Efectos 
天气 |Weather |Météo |Погода |날씨 |天候 |Tiempo 
凝结尾迹 |Contrails |Traînées |Следы |비행운 |飛行機雲 |Estelas 
超分 |SR |SR |SR |SR |SR |SR 
游戏 |Game |Jeu |Игра |게임 |ゲーム |Juego 
未收到启动记录，请检查下方组件和 BepInEx 日志。|No startup record. Check components and BepInEx log.|Aucun démarrage enregistré. Vérifiez les fichiers et le journal BepInEx.|Нет записи запуска. Проверьте файлы и журнал BepInEx.|시작 기록 없음. 구성 요소와 BepInEx 로그를 확인하세요.|起動記録がありません。構成ファイルと BepInEx ログを確認してください。|Sin registro de inicio. Comprueba los componentes y el registro de BepInEx.
预加载器与美化包版本不匹配，已跳过扩展。|Preloader version mismatch.|Version du préchargeur incompatible.|Несовместимая версия загрузчика.|프리로더 버전 불일치.|プリローダーのバージョンが一致しません。|Versión del precargador incompatible.
预加载器  |Preloader  |Préchargeur  |Загрузчик  |프리로더  |プリローダー  |Precargador  
已运行 · |Started · |Démarré · |Запущен · |시작됨 · |起動済み · |Iniciado · 
启动时已关闭，重新开启后请重启游戏。|Disabled at startup. Restart after enabling.|Désactivé au lancement. Redémarrez après activation.|Отключено при запуске. После включения перезапустите игру.|시작 시 꺼짐. 켠 후 재시작하세요.|起動時に無効でした。有効にして再起動してください。|Desactivado al iniciar. Actívalo y reinicia.
需要 DirectX 12 图形模式。|DirectX 12 required.|DirectX 12 requis.|Требуется DirectX 12.|DirectX 12 필요.|DirectX 12 が必要です。|Se requiere DirectX 12.
渲染扩展已加载。|Renderer loaded. |Rendu chargé. |Рендер загружен. |렌더러 로드됨. |レンダラーを読み込みました。|Renderizador cargado. 
已选择 30、40 系社区兼容模型。|RTX 30/40 community model.|Modèle communautaire RTX 30/40.|Модель сообщества RTX 30/40.|RTX 30/40 커뮤니티 모델.|RTX 30/40 コミュニティモデル。|Modelo comunitario para RTX 30/40.
已选择 50 系原签名模型。|RTX 50 signed model.|Modèle signé RTX 50.|Подписанная модель RTX 50.|RTX 50 서명된 모델.|RTX 50 署名済みモデル。|Modelo firmado para RTX 50.
云层运动与轮廓保护|Cloud motion and edges|Mouvement et contours|Облака и контуры|구름 움직임과 윤곽|雲の動きと輪郭|Movimiento y bordes de nubes
设置已更改，重启后生效。|Restart to apply changes.|Redémarrez pour appliquer.|Перезапустите для применения.|변경 적용 시 재시작 필요.|変更の適用には再起動が必要です。|Reinicia para aplicar los cambios.
渲染总开关已关闭。|Rendering extensions off.|Extensions de rendu désactivées.|Расширения рендера отключены.|렌더링 확장 꺼짐.|描画拡張は無効です。|Extensiones de renderizado desactivadas.
请勾选超分辨率、神经渲染或帧生成。|Select upscaling, neural rendering or frame generation.|Activez la mise à l’échelle, le rendu neuronal ou la génération d’images.|Выберите масштабирование, нейрорендеринг или генерацию кадров.|업스케일링, 신경망 렌더링 또는 프레임 생성을 선택하세요.|アップスケール、ニューラル描画、フレーム生成のいずれかを選んでください。|Elige reescalado, renderizado neuronal o generación de fotogramas.
本次未启用。确认组件与总开关后重启游戏。|Inactive. Check files and master switch, then restart.|Inactif. Vérifiez les fichiers et l’activation puis redémarrez.|Неактивно. Проверьте файлы и настройки, затем перезапустите игру.|비활성. 파일과 전체 스위치를 확인한 후 재시작하세요.|無効です。ファイルと全体設定を確認して再起動してください。|Inactivo. Comprueba los archivos y el interruptor general y reinicia.
此版渲染桥接需要 NVIDIA 显卡|NVIDIA GPU required|GPU NVIDIA requis|Нужна видеокарта NVIDIA|NVIDIA GPU 필요|NVIDIA GPU が必要|Se requiere GPU NVIDIA
30 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、50% 分辨率|30 · Experimental community model, Light 50% recommended|30 · Modèle expérimental, Léger 50 % conseillé|30 · Экспериментальная модель, рекомендуется лёгкая 50%|30 · 실험적 커뮤니티 모델, 경량 50% 권장|30 · 試験的なコミュニティモデル、軽量 50% 推奨|30 · Modelo comunitario experimental, ligero al 50% recomendado
40 系 · 社区兼容神经渲染（实验性）· 建议轻量模型、65% 分辨率|40 · Experimental community model, Light 65% recommended|40 · Modèle expérimental, Léger 65 % conseillé|40 · Экспериментальная модель, рекомендуется лёгкая 65%|40 · 실험적 커뮤니티 모델, 경량 65% 권장|40 · 試験的なコミュニティモデル、軽量 65% 推奨|40 · Modelo comunitario experimental, ligero al 65% recomendado
50 系 · 支持原签名神经渲染模型|50 · Signed model supported|50 · Modèle signé pris en charge|50 · Поддерживается подписанная модель|50 · 서명된 모델 지원|50 · 署名済みモデル対応|50 · Admite modelo firmado
未识别为 GeForce RTX 30、40 或 50 系，请核对显卡型号|Check GPU model (RTX 30/40/50)|Vérifiez le GPU (RTX 30/40/50)|Проверьте видеокарту (RTX 30/40/50)|GPU 모델 확인 (RTX 30/40/50)|GPU を確認 (RTX 30/40/50)|Comprueba la GPU (RTX 30/40/50)
显卡  |GPU  |GPU  |GPU  |GPU  |GPU  |GPU  
图形接口  |API  |API  |API  |API  |API  |API  
，请使用 DirectX 12 启动|, launch with DX12|, lancez en DX12|, запустите с DX12|, DX12로 시작|、DX12 で起動|, inicia con DX12
帧生成支持情况以任务内运行状态为准|Verify frame generation in flight|Vérifiez la génération d’images en vol|Проверьте генерацию кадров в полёте|비행 중 프레임 생성 확인|飛行中にフレーム生成を確認|Comprueba la generación de fotogramas en vuelo
本次无法使用渲染增强|Rendering extensions unavailable|Extensions indisponibles|Расширения недоступны|렌더링 확장 사용 불가|描画拡張は利用不可|Extensiones no disponibles
正在后台校验渲染组件…|Checking components…|Vérification…|Проверка…|구성 요소 확인 중…|構成を確認中…|Comprobando componentes…
渲染组件校验通过|Components verified|Composants vérifiés|Проверено компонентов|구성 요소 확인 완료|構成を確認済み|Componentes verificados
版本不符或文件损坏|Wrong version or damaged|Version incorrecte ou fichier endommagé|Неверная версия или повреждение|버전 오류 또는 손상|バージョン違いまたは破損|Versión incorrecta o dañada
无读取权限|Read denied|Lecture refusée|Нет доступа|읽기 거부됨|読み取り拒否|Lectura denegada
缺失|Missing|Absent|Нет файла|누락|不足|Falta
校验失败|Check failed|Échec|Ошибка проверки|확인 실패|確認失敗|Error de verificación
检查已取消|Cancelled|Annulé|Отменено|취소됨|キャンセル済み|Cancelado
共用|Shared|Commun|Общее|공유|共有|Compartido
渲染扩展不可用|Renderer unavailable|Rendu indisponible|Рендер недоступен|렌더러 사용 불가|レンダラーは利用不可|Renderizador no disponible
不可用| unavailable| indisponible| недоступно| 사용 불가| 利用不可| no disponible
请将完整分享包解压到游戏根目录，核对以上路径后重启游戏。|Extract the full package into the game folder and restart.|Extrayez le pack complet dans le dossier du jeu et redémarrez.|Распакуйте полный архив в папку игры и перезапустите её.|전체 패키지를 게임 폴더에 풀고 재시작하세요.|パッケージ全体をゲームフォルダーに展開し再起動してください。|Extrae todo el paquete en la carpeta del juego y reinicia.
正在等待主相机画面|Waiting for camera|Attente de la caméra|Ожидание камеры|카메라 대기 중|カメラ待機中|Esperando cámara
等待游戏主相机输入|Waiting for camera|Attente de la caméra|Ожидание камеры|카메라 대기 중|カメラ待機中|Esperando cámara
等待 DX12 渲染输入|Waiting for DX12|Attente de DX12|Ожидание DX12|DX12 대기 중|DX12 待機中|Esperando DX12
等待主视图云层|Waiting for clouds|Attente des nuages|Ожидание облаков|구름 대기 중|雲を待機中|Esperando nubes
直接矢量|Direct vectors|Vecteurs directs|Прямые векторы|직접 벡터|直接ベクトル|Vectores directos
原版云估算|Native cloud estimate|Estimation des nuages natifs|Оценка штатных облаков|기본 구름 추정|標準の雲の推定値|Estimación de nubes nativas
已提交|Submitted|Envoyées|Отправлено|제출됨|送信済み|Enviado
跳过|Skipped|Ignorées|Пропущено|건너뜀|スキップ|Omitido
超分关闭|SR off|SR désactivé|SR выкл.|SR 꺼짐|SR 無効|SR desactivado
原生抗锯齿|Native AA|AA natif|Нативное сглаживание|기본 AA|ネイティブ AA|AA nativo
超分辨率|Upscaling|Mise à l’échelle|Масштабирование|업스케일링|アップスケール|Reescalado
质量|Quality|Qualité|Качество|품질|画質|Calidad
平衡|Balanced|Équilibré|Баланс|균형|バランス|Equilibrado
性能|Performance|Performance|Скорость|성능|性能|Rendimiento
已处理|Processed|Traitées|Обработано|처리됨|処理済み|Procesado
已启用，等待倍率统计|Waiting for multiplier|Attente du multiplicateur|Ожидание множителя|배율 대기 중|倍率待機中|Esperando multiplicador
上个周期运行 |Last interval ×|Dernière période ×|Прошлый период ×|최근 구간 ×|直近の区間 ×|Último intervalo ×
上个周期有中断|Interrupted|Interrompu|Прервано|중단됨|中断|Interrumpido
上个周期未运行|Inactive|Inactif|Неактивно|비활성|無効|Inactivo
本次已执行|Executed|Exécuté|Выполнено|실행됨|実行済み|Ejecutado
库已加载，等待执行记录|Loaded, awaiting execution|Chargé, en attente|Загружено, ожидание|로드됨, 실행 대기|読み込み済み、実行待ち|Cargado, esperando ejecución
库已加载，等待运行记录|Loaded, awaiting activity|Chargé, en attente|Загружено, ожидание|로드됨, 활성화 대기|読み込み済み、動作待ち|Cargado, esperando actividad
未加载|Not loaded|Non chargé|Не загружено|로드 안 됨|未読み込み|Sin cargar
夜视中，暂停增强|Paused in night vision|Pause en vision nocturne|Пауза с ПНВ|야간 투시 중 일시 정지|暗視中は停止|En pausa con visión nocturna
夜视暂停|Night vision pause|Pause de nuit|Пауза с ПНВ|야간 투시 일시 정지|暗視中の停止|Pausa por visión nocturna
已暂停|Paused|En pause|Пауза|일시 정지|一時停止|En pausa
已关闭|Off|Désactivé|Выкл.|꺼짐|オフ|Desactivado
关闭|Off|Désactivé|Выкл.|꺼짐|オフ|Desactivado
神经渲染|Neural rendering|Rendu neuronal|Нейрорендеринг|신경망 렌더링|ニューラル描画|Renderizado neuronal
帧生成|Frame generation|Génération d’images|Генерация кадров|프레임 생성|フレーム生成|Generación de fotogramas
上个统计周期|Last interval|Dernière période|Прошлый период|최근 구간|直近の区間|Último intervalo
平均帧时间|Mean frame time|Temps moyen|Среднее время кадра|평균 프레임 시간|平均フレーム時間|Tiempo medio de fotograma
最长帧时间|Worst frame|Temps maximal|Максимальное время кадра|최장 프레임|最長フレーム|Peor fotograma
低帧率|low|minimum|минимум|하위|低位|mínimo
秒，插帧前|s, before FG|s, avant génération|с, до генерации|초, 프레임 생성 전|秒、フレーム生成前| s, antes de FG
超过|Over|Plus de|Свыше|초과|超過|Más de
帧/秒|FPS|IPS|FPS|FPS|FPS|FPS
 帧| frames| images| кадр.| 프레임| フレーム| fotogramas
 次|×|×|×|×|×|×
 倍|×|×|×|×|×|×";
        const string ChoiceRows = @"Neural/Model|High quality,Light|Haute qualité,Léger|Высокое качество,Лёгкая|고품질,경량|高画質,軽量|Alta calidad,Ligero
Neural/Quality|Performance,Balanced,Quality,Native AA|Performance,Équilibré,Qualité,AA natif|Скорость,Баланс,Качество,Нативное сглаживание|성능,균형,품질,기본 AA|性能,バランス,画質,ネイティブ AA|Rendimiento,Equilibrado,Calidad,AA nativo
Effects/CinematicLook|Atmospheric,Realistic,Tactical|Atmosphérique,Réaliste,Tactique|Атмосферный,Реалистичный,Тактический|분위기,사실적,전술|雰囲気重視,リアル,戦術|Ambiental,Realista,Táctico
QoL/NightVisionLook|Green phosphor,White phosphor,Fusion|Phosphore vert,Phosphore blanc,Fusion|Зелёный люминофор,Белый люминофор,Комбинированный|녹색 형광,백색 형광,융합|緑色蛍光,白色蛍光,融合|Fósforo verde,Fósforo blanco,Fusión
Weather/SeedMode|Random,Mission,Fixed|Aléatoire,Mission,Fixe|Случайное,Из миссии,Фиксированное|무작위,임무,고정|ランダム,ミッション,固定|Aleatoria,Misión,Fija
Weather/Quality|Low,Medium,High,Ultra,Custom|Basse,Moyenne,Haute,Ultra,Personnalisée|Низкое,Среднее,Высокое,Ультра,Своё|낮음,중간,높음,최고,사용자 지정|低,中,高,最高,カスタム|Baja,Media,Alta,Ultra,Personalizada
Weather/NativeCloudEdges|Stock,Fine,Ultra,Compatibility,Balanced|Par défaut,Fin,Ultra,Compatibilité,Équilibré|Штатно,Высокое,Ультра,Совместимость,Баланс|기본,정밀,최고,호환,균형|標準,高精細,最高,互換,バランス|Original,Fina,Ultra,Compatibilidad,Equilibrada
Weather/NativeCloudMarch|Stock,Balanced,Performance|Par défaut,Équilibré,Performance|Штатно,Баланс,Скорость|기본,균형,성능|標準,バランス,性能|Original,Equilibrado,Rendimiento
Weather/OceanReflectionQuality|Performance,Balanced,Fine|Performance,Équilibré,Fin|Скорость,Баланс,Высокое|성능,균형,정밀|性能,バランス,高精細|Rendimiento,Equilibrada,Fina
Hangar/HangarListStyle|Stock,Compact grid,Rank sidebar|Par défaut,Grille compacte,Volet par rang|Штатный,Сетка,По рангам|기본,간략 격자,계급 사이드바|標準,コンパクト表示,階級別サイドバー|Original,Cuadrícula compacta,Panel por rango
Hangar/WeaponPickerStyle|Compact popup,Full browser|Fenêtre compacte,Liste complète|Компактный,Полный|간략 팝업,전체 탐색기|簡易ポップアップ,全画面一覧|Menú compacto,Explorador completo
Hangar/WeaponSlots|Stock bar,Bar and markers,Markers first|Barre seule,Barre et repères,Repères prioritaires|Штатная панель,Панель и метки,Приоритет меток|기본 바,바와 표시,표시 우선|標準バー,バーとマーカー,マーカー優先|Barra original,Barra y marcas,Marcas primero
Hangar/PylonLabels|Beside aircraft,Near pylons|À côté de l’avion,Près des pylônes|По бокам самолёта,У пилонов|기체 옆,장착점 근처|機体の横,パイロン付近|Junto al avión,Junto a los pilones
Weather/WeatherCommand|None,Resume mission weather,Regenerate clouds,Clear,Few clouds,Partly cloudy,Overcast,Steady rain,Thunderstorm,Sea fog,Passing front|Aucune,Reprendre la météo,Recréer les nuages,Ciel clair,Peu nuageux,Partiellement nuageux,Couvert,Pluie continue,Orage,Brume de mer,Passage de front|Нет,Погода миссии,Обновить облака,Ясно,Малооблачно,Переменная облачность,Пасмурно,Затяжной дождь,Гроза,Морской туман,Прохождение фронта|없음,임무 날씨로 복귀,구름 재생성,맑음,구름 조금,구름 많음,흐림,지속적인 비,뇌우,해무,전선 통과|なし,ミッションの天候に戻す,雲を再生成,快晴,雲少なめ,雲多め,曇天,持続的な雨,雷雨,海霧,前線通過|Ninguna,Volver al tiempo de la misión,Regenerar nubes,Despejado,Poco nuboso,Parcialmente nuboso,Cubierto,Lluvia continua,Tormenta eléctrica,Niebla marina,Paso de frente";
        // Chinese key or stable config path, EN / FR / RU / KO / JA / ES labels, optional help in the same order.
        const string TextRows = @"常规|General|Général|Общие|일반|一般|General
天气控制与风场|Weather and wind|Météo et vent|Погода и ветер|날씨와 바람|天候と風|Tiempo y viento
体积云与性能诊断|Clouds and performance|Nuages et performances|Облака и производительность|구름과 성능|雲と性能|Nubes y rendimiento
天空与大气|Sky and atmosphere|Ciel et atmosphère|Небо и атмосфера|하늘과 대기|空と大気|Cielo y atmósfera
降水与海洋|Precipitation and ocean|Précipitations et océan|Осадки и океан|강수와 바다|降水と海|Precipitaciones y océano
环境美化|Environment|Environnement|Окружение|환경|環境|Entorno
飞行特效|Flight effects|Effets de vol|Эффекты полёта|비행 효과|飛行効果|Efectos de vuelo
电影效果与夜视仪|Cinematic effects and night vision|Effets cinéma et vision nocturne|Киноэффекты и ночное видение|시네마틱 효과와 야간 투시|映像効果と暗視|Efectos de cine y visión nocturna
地形网格与平视显示|Terrain grid and HUD|Grille du relief et HUD|Сетка рельефа и ИЛС|지형 격자와 HUD|地形グリッドと HUD|Cuadrícula y HUD
神经渲染与帧生成|Neural rendering and frame generation|Rendu neuronal et génération d’images|Нейрорендеринг и генерация кадров|신경망 렌더링과 프레임 생성|ニューラル描画とフレーム生成|Renderizado neuronal y generación de fotogramas
机库|Hangar|Hangar|Ангар|격납고|格納庫|Hangar
General/Language|Language|Langue|Язык|언어|言語|Idioma|F1 menu language. Changes immediately.|Langue du menu F1. Effet immédiat.|Язык меню F1. Изменяется сразу.|F1 메뉴 언어를 즉시 변경합니다.|F1 メニューの言語がすぐに切り替わります。|Cambia el idioma del menú F1 al instante.
General/Enabled|Enable Dawn|Activer Dawn|Включить Dawn|Dawn 활성화|Dawn を有効化|Activar Dawn|Disable visual and weather modules. Settings stay available.|Désactive les effets et la météo. Les réglages restent accessibles.|Отключает эффекты и погоду. Настройки остаются доступны.|끄면 시각 효과와 날씨가 중지됩니다. 설정은 유지됩니다.|オフにすると視覚効果と天候が停止します。設定は引き続き利用できます。|Desactiva los efectos visuales y el tiempo. Los ajustes siguen disponibles.
General/Presets|Quality presets|Préréglages|Пресеты качества|품질 프리셋|画質プリセット|Ajustes de calidad|Applies once to clouds, reflections, FFT and ground detail. Keeps cloud mode and DLSS/XeSS. Performance disables FFT.|Ajuste nuages, reflets, FFT et détails au sol sans changer de mode de nuages ni DLSS/XeSS. Performance coupe la FFT.|Меняет облака, отражения, FFT и детализацию. Сохраняет режим облаков и DLSS/XeSS. Быстрый режим отключает FFT.|구름, 반사, FFT 및 지면에 한 번 적용합니다. 구름 모드와 DLSS/XeSS는 유지합니다. 성능 모드는 FFT를 끕니다.|雲、反射、FFT、地表の詳細に一度だけ適用します。雲モードと DLSS/XeSS は維持し、性能優先では FFT を無効にします。|Ajusta nubes, reflejos, FFT y suelo una vez. Conserva el modo de nubes y DLSS/XeSS. Rendimiento desactiva FFT.
General/Tools|Dawn 0.3.0 Early Access|Dawn 0.3.0 · Accès anticipé|Dawn 0.3.0 · Ранний доступ|Dawn 0.3.0 얼리 액세스|Dawn 0.3.0 早期アクセス|Dawn 0.3.0 · Acceso anticipado|Export a local report to BepInEx or back up and reset all Dawn options except language.|Exporter un rapport local dans BepInEx ou sauvegarder et réinitialiser Dawn sauf la langue.|Сохранить отчёт в BepInEx или создать копию и сбросить настройки Dawn, кроме языка.|BepInEx에 보고서를 저장하거나 백업 후 언어를 제외한 Dawn 설정을 초기화합니다.|BepInEx にレポートを保存するか、バックアップ後に言語以外の設定をリセットします。|Exporta un informe a BepInEx o crea una copia y restablece todos los ajustes de Dawn salvo el idioma.
Neural/Enabled|Rendering extensions|Extensions de rendu|Расширения рендеринга|렌더링 확장|描画拡張|Extensiones de renderizado|Master switch for DLSS, neural rendering and XeSS. Requires DX12.|Active DLSS, rendu neuronal et XeSS. Nécessite DX12.|Общий переключатель DLSS, нейрорендеринга и XeSS. Нужен DX12.|DLSS, 신경망 렌더링 및 XeSS의 전체 스위치입니다. DX12가 필요합니다.|DLSS、ニューラル描画、XeSS の全体スイッチです。DX12 が必要です。|Control general de DLSS, renderizado neuronal y XeSS. Requiere DX12.
Neural/Render|DLSS 5 neural rendering|Rendu neuronal DLSS 5|Нейрорендеринг DLSS 5|DLSS 5 신경망 렌더링|DLSS 5 ニューラル描画|Renderizado neuronal DLSS 5|High GPU cost. RTX 30/40 use an unsigned community model, RTX 50 a signed model.|Coûteux. Modèle communautaire non signé sur RTX 30/40, signé sur RTX 50.|Высокая нагрузка. На RTX 30/40 модель сообщества без подписи, на RTX 50 подписанная.|GPU 부하가 높습니다. RTX 30/40은 서명되지 않은 커뮤니티 모델, RTX 50은 서명된 모델을 사용합니다.|GPU 負荷が高く、RTX 30/40 は未署名のコミュニティモデル、RTX 50 は署名済みモデルを使用します。|Carga alta de GPU. RTX 30/40 usa un modelo comunitario sin firma y RTX 50 uno firmado.
Neural/Model|Neural model|Modèle neuronal|Нейромодель|신경망 모델|ニューラルモデル|Modelo neuronal|Light uses less VRAM.|Le modèle léger consomme moins de mémoire vidéo.|Лёгкая модель экономит видеопамять.|경량 모델은 VRAM을 적게 사용합니다.|軽量モデルは VRAM 使用量を抑えます。|El modelo ligero usa menos VRAM.
Neural/Strength|Neural strength (%)|Intensité neuronale (%)|Сила обработки (%)|모델 강도 (%)|モデルの強度 (%)|Intensidad neuronal (%)|Blend the model output with the original frame.|Mélange le rendu et l’image d’origine.|Смешивает результат модели с исходным кадром.|원본 프레임과 모델 출력을 혼합합니다.|元のフレームとモデル出力を合成します。|Mezcla la salida del modelo con la imagen original.
Neural/Colour|Model colour influence (%)|Influence sur les couleurs (%)|Влияние на цвет (%)|모델 색상 영향 (%)|モデルの色の影響 (%)|Influencia del color (%)|Lower to retain weather colours.|Réduire pour préserver les couleurs météo.|Уменьшите для сохранения цветов погоды.|낮출수록 날씨 색상이 유지됩니다.|下げると天候の色合いを保てます。|Baja el valor para conservar los colores del tiempo.
Neural/Scale|Model resolution (%)|Résolution du modèle (%)|Разрешение модели (%)|모델 해상도 (%)|モデル解像度 (%)|Resolución del modelo (%)|Relative to the frame before upscaling. Lower is faster.|Par rapport à l’image avant mise à l’échelle. Réduire pour accélérer.|Доля размера до масштабирования. Ниже — быстрее.|업스케일링 전 기준입니다. 낮을수록 빠릅니다.|拡大前の解像度を基準とし、下げると高速になります。|Relativa a la imagen antes de reescalar. Un valor menor mejora el rendimiento.
Neural/Quality|Upscaling mode|Mode de mise à l’échelle|Режим масштабирования|업스케일링 모드|アップスケールモード|Modo de reescalado|Requires DLSS upscaling.|Nécessite la mise à l’échelle DLSS.|Требует масштабирования DLSS.|DLSS 업스케일링이 필요합니다.|DLSS アップスケールが必要です。|Requiere reescalado DLSS.
Neural/Generate|XeSS frame generation|Génération d’images XeSS|Генерация кадров XeSS|XeSS 프레임 생성|XeSS フレーム生成|Generación de fotogramas XeSS|Generate frames using depth and motion vectors.|Utilise profondeur et vecteurs de mouvement.|Использует глубину и векторы движения.|깊이와 모션 벡터로 프레임을 생성합니다.|深度とモーションベクトルからフレームを生成します。|Genera fotogramas con profundidad y vectores de movimiento.
Neural/Upscale|DLSS super resolution|Super résolution DLSS|Сверхразрешение DLSS|DLSS 초해상도|DLSS 超解像|Superresolución DLSS|Works independently of neural rendering and frame generation.|Indépendant du rendu neuronal et de la génération d’images.|Работает независимо от нейрорендеринга и генерации кадров.|신경망 렌더링 및 프레임 생성과 별개로 작동합니다.|ニューラル描画やフレーム生成とは独立して動作します。|Funciona independientemente del renderizado neuronal y de la generación de fotogramas.
Neural/Multiplier|Frame multiplier|Multiplicateur d’images|Множитель кадров|프레임 배율|フレーム倍率|Multiplicador de fotogramas|Requires frame generation.|Nécessite la génération d’images.|Требует генерации кадров.|프레임 생성이 필요합니다.|フレーム生成が必要です。|Requiere generación de fotogramas.
Neural/Hud|Protect HUD|Protéger le HUD|Защита ИЛС|HUD 보호|HUD 保護|Proteger HUD|Preserve instrument edges.|Préserve les contours des instruments.|Сохраняет контуры индикаторов.|계기 윤곽을 유지합니다.|計器の輪郭を保ちます。|Conserva los contornos de los instrumentos.
Neural/Cockpit|Native cockpit resolution|Résolution native du cockpit|Исходное разрешение кабины|조종석 기본 해상도|コックピットの元解像度|Resolución nativa de cabina|Keep cockpit instruments sharp.|Conserve la netteté des instruments.|Сохраняет чёткость приборов.|조종석 계기를 선명하게 유지합니다.|計器を鮮明に保ちます。|Mantiene nítidos los instrumentos.
Neural/PauseNight|Pause during night vision|Pause en vision nocturne|Пауза с ПНВ|야간 투시 중 일시 정지|暗視中は停止|Pausa con visión nocturna|Suspend rendering enhancements with night vision.|Suspend les effets de rendu en vision nocturne.|Приостанавливает улучшения при включении ПНВ.|야간 투시 중 렌더링 개선을 중단합니다.|暗視中は描画拡張を停止します。|Pausa las mejoras de renderizado con visión nocturna.
Neural/Rates|Show FPS and multiplier|Afficher IPS et multiplicateur|Показать FPS и множитель|FPS와 배율 표시|FPS と倍率を表示|Mostrar FPS y multiplicador|Display reported frame rates.|Affiche les fréquences mesurées.|Показывает частоту кадров.|보고된 프레임 속도를 표시합니다.|計測されたフレームレートを表示します。|Muestra la tasa de fotogramas registrada.
Neural/DetailedLog|Verbose rendering log|Journal de rendu détaillé|Подробный журнал|상세 렌더링 로그|詳細描画ログ|Registro detallado|For troubleshooting only.|Pour le dépannage.|Для диагностики.|문제 진단 전용입니다.|問題の調査用です。|Solo para diagnóstico.
Neural/CloudMotion|Cloud motion and silhouettes|Mouvement et contours|Движение облаков и контуры|구름 움직임과 윤곽|雲の動きと輪郭|Movimiento y siluetas de nubes|Protect aircraft edges in the main DX12 view with native clouds.|Protège les contours en vue principale DX12 avec nuages natifs.|Защищает контуры самолёта при штатных облаках в основном виде DX12.|기본 구름을 사용하는 DX12 주 화면에서 기체 윤곽을 보호합니다.|標準の雲を使用する DX12 メイン画面で機体の輪郭を保護します。|Protege la silueta del avión en la vista principal DX12 con nubes nativas.
Neural/Status|Session status|État de la session|Состояние сеанса|세션 상태|セッション状態|Estado de sesión|Check GPU and rendering components.|Vérifie le GPU et les composants de rendu.|Проверка видеокарты и компонентов.|GPU와 렌더링 구성 요소를 확인합니다.|GPU と描画コンポーネントを確認します。|Comprueba la GPU y los componentes gráficos.
Weather/Enabled|Enable weather|Activer la météo|Включить погоду|날씨 활성화|天候を有効化|Activar tiempo|Turns on Dawn weather, clouds, ocean and sky.|Active la météo, les nuages, l’océan et le ciel de Dawn.|Включает погоду, облака, океан и небо Dawn.|Dawn의 날씨, 구름, 바다 및 하늘을 켭니다.|Dawn の天候、雲、海、空を有効にします。|Activa el tiempo, las nubes, el mar y el cielo de Dawn.
Weather/LowSpecClouds|Lightweight clouds|Nuages légers|Облегчённые облака|경량 구름|軽量雲|Nubes ligeras|Off uses native volumetric clouds.|Désactivé pour les nuages volumétriques natifs.|Выключите для штатных объёмных облаков.|끄면 기본 체적 구름을 사용합니다.|オフでは標準のボリューム雲を使用します。|Desactiva para usar las nubes volumétricas originales.
Weather/SunShaftsEnabled|Sun shafts|Rayons de soleil|Солнечные лучи|햇살|光芒|Rayos de sol|Uses native cloud occlusion.|Utilise l’occultation des nuages natifs.|Учитывает затенение штатными облаками.|기본 구름의 빛 차단을 사용합니다.|標準の雲による遮光を使用します。|Usa la oclusión de las nubes nativas.
Weather/SkyPhenomenaEnabled|Night sky effects|Ciel nocturne|Эффекты ночного неба|밤하늘 효과|夜空の効果|Efectos del cielo nocturno
Weather/AtmosphericHaze|Atmospheric haze|Brume atmosphérique|Атмосферная дымка|대기 연무|大気のかすみ|Bruma atmosférica
Weather/CloudFuzz|Light cloud edge softness|Bords des nuages légers|Мягкость краёв лёгких облаков|얇은 구름 경계 부드러움|薄雲の縁の柔らかさ|Suavidad de nubes finas
Weather/DarkNightsEnabled|Darker nights|Nuits plus sombres|Более тёмные ночи|더 어두운 밤|夜を暗くする|Noches más oscuras
Weather/RainVisualsEnabled|Rain streaks|Traînées de pluie|Струи дождя|빗줄기|雨筋|Trazos de lluvia
Weather/RainDensity|Rain density|Densité de pluie|Плотность дождя|빗줄기 밀도|雨の密度|Densidad de lluvia
Weather/RainAtmosphereEnabled|Rain mist and dimming|Brume et assombrissement|Туман и затемнение в дождь|비안개와 감광|雨霧と減光|Bruma y oscurecimiento por lluvia
Weather/RainAudioEnabled|Rain and thunder audio|Pluie et tonnerre|Звуки дождя и грома|비와 천둥 소리|雨と雷の音|Sonido de lluvia y truenos
Weather/LightningEnabled|Lightning and cloud flashes|Éclairs et flashs|Молнии и вспышки|번개와 구름 섬광|稲妻と雲の閃光|Rayos y destellos en nubes
Weather/ReducedFlashes|Hide flashes, keep thunder|Masquer les flashs, garder le tonnerre|Скрыть вспышки, оставить гром|섬광만 숨기기|雷鳴のみ残す|Ocultar destellos y conservar truenos
Weather/CanopyRainEnabled|Canopy droplets|Gouttes sur la verrière|Капли на фонаре|캐노피 물방울|キャノピーの水滴|Gotas en la cabina
Weather/CanopyShaderEnabled|Canopy rain streaks|Ruissellement sur la verrière|Потёки на фонаре|캐노피 빗물 자국|キャノピーの雨筋|Regueros en la cabina
Weather/TerrainRainEnabled|Wet ground|Sol mouillé|Мокрая земля|젖은 지면|濡れた地面|Suelo mojado
Weather/TerrainSnowEnabled|Ground snow|Neige au sol|Снег на земле|지면 적설|地表の積雪|Nieve en el suelo
Weather/TerrainDetailEnabled|Terrain detail|Détails du terrain|Детализация рельефа|지형 세부 묘사|地形の詳細|Detalle del terreno
Weather/OceanWavesEnabled|Waves and whitecaps|Vagues et écume|Волны и гребни|파도와 흰 물결|波と白波|Olas y espuma|Required for enhanced ocean lighting and FFT.|Requis pour l’éclairage de l’océan et la FFT.|Нужно для освещения океана и FFT.|향상된 해양 조명과 FFT에 필요합니다.|海面の照明強化と FFT に必要です。|Necesario para la iluminación del océano y FFT.
Weather/OceanInteractionsEnabled|Wakes and downwash|Sillage et souffle des rotors|Кильватер и поток винта|항적과 하강풍|航跡と吹き下ろし|Estelas y flujo descendente
Weather/SeaSprayEnabled|Sea spray|Embruns|Морские брызги|물보라|波しぶき|Salpicaduras
Weather/OceanLightingEnabled|Ocean lighting|Éclairage de l’océan|Освещение океана|해양 조명|海面の照明|Iluminación del océano|Requires waves and whitecaps.|Nécessite vagues et écume.|Требует волн и гребней.|파도와 흰 물결이 필요합니다.|波と白波が必要です。|Requiere olas y espuma.
Weather/OceanSkyEnabled|Sky and cloud reflections|Reflets du ciel et des nuages|Отражения неба и облаков|하늘과 구름 반사|空と雲の反射|Reflejos de cielo y nubes|Requires ocean lighting. Uses an approximate sky reflection.|Nécessite l’éclairage de l’océan. Reflet approximatif du ciel.|Нужно освещение океана. Использует приближённое отражение неба.|해양 조명이 필요합니다. 하늘 반사는 근사치입니다.|海面の照明が必要です。空の反射を近似します。|Requiere iluminación del océano. Estima el reflejo del cielo.
Weather/OceanReflection|Reflection strength|Intensité des reflets|Сила отражений|반사 강도|反射の強さ|Intensidad de reflejos
Weather/OceanSun|Sun glint|Reflet solaire|Солнечные блики|햇빛 반짝임|太陽のきらめき|Destellos solares
Weather/OceanRoughness|Surface roughness|Rugosité de la surface|Шероховатость воды|수면 거칠기|水面の粗さ|Rugosidad del agua
Weather/OceanColour|Water colour contrast|Contraste de l’eau|Контраст цвета воды|물 색상 대비|水の色のコントラスト|Contraste del agua
Weather/OceanReflectionQuality|Reflection quality|Qualité des reflets|Качество отражений|반사 품질|反射品質|Calidad de reflejos|Higher resolution and refresh rate cost more GPU time.|Une résolution et une fréquence élevées sollicitent le GPU.|Чем выше разрешение и частота обновления, тем выше нагрузка.|해상도와 갱신 빈도가 높을수록 GPU 부하가 증가합니다.|解像度と更新頻度を上げると GPU 負荷が増えます。|Una resolución y una frecuencia mayores aumentan la carga de GPU.
Weather/OceanSaturation|Water saturation|Saturation de l’eau|Насыщенность воды|물 채도|水の彩度|Saturación del agua
Weather/OceanScale|Wave spacing|Espacement des vagues|Расстояние между волнами|파도 간격|波の間隔|Separación de olas
Weather/OceanRipples|Ripple strength|Intensité des rides|Сила ряби|잔물결 강도|さざ波の強さ|Intensidad de ondulaciones
Weather/OceanFoam|Whitecap coverage|Couverture d’écume|Площадь пены|흰 물결 면적|白波の割合|Cobertura de espuma
Weather/OceanFftEnabled|FFT waves|Vagues FFT|Волны FFT|FFT 파도|FFT 波浪|Olas FFT|Requires waves and ocean lighting. Adds CPU and texture upload cost near the sea.|Nécessite vagues et éclairage. Charge CPU et transfert de textures accrus en vol rasant.|Требует волн и освещения. У воды растут нагрузка на ЦП и объём передачи текстур.|파도와 해양 조명이 필요합니다. 바다 근처에서 CPU 및 텍스처 전송 부하가 증가합니다.|波と海面の照明が必要です。海の近くでは CPU とテクスチャ転送の負荷が増加します。|Requiere olas e iluminación del océano. Aumenta el uso de CPU y las transferencias de texturas cerca del mar.
Weather/OceanStormGain|Storm wave multiplier|Vagues d’orage (×)|Множитель штормовых волн|폭풍 파고 배율|嵐の波高倍率|Multiplicador de oleaje|FFT storm height only. 1× keeps baseline height.|Hauteur FFT par orage. 1× conserve la hauteur normale.|Высота FFT в грозу. 1× сохраняет обычную высоту.|FFT 폭풍 파고에만 적용합니다. 1×는 기본 높이입니다.|嵐の FFT 波高のみ対象です。1× は基準の高さです。|Solo afecta a la altura de olas FFT en tormentas. 1× conserva la altura base.
Weather/TapeMoves|Weather progression|Évolution météo|Смена погоды|날씨 변화|天候の推移|Evolución del tiempo|Mission weather randomness sets round length. 0% holds conditions, 50% gives 180–360 s and 100% gives 60–240 s.|Aléa météo de la mission. 0 % fixe, 50 % donne 180–360 s et 100 % donne 60–240 s.|Случайность погоды миссии. 0 % без смены, 50 % даёт 180–360 с, 100 % даёт 60–240 с.|임무 날씨 무작위성에 따라 0%는 고정, 50%는 180~360초, 100%는 60~240초입니다.|ミッションの天候ランダム度が 0% なら固定、50% で180～360秒、100% で60～240秒です。|La aleatoriedad del tiempo de la misión determina la duración. 0% fija el tiempo, 50% da 180–360 s y 100% da 60–240 s.
Weather/Pace|Transition speed|Vitesse de transition|Скорость перехода|전환 속도|変化速度|Velocidad de transición|Host only. From 1 (slow) to 6 (fast). Does not change round duration.|Hôte uniquement. De 1 (lent) à 6 (rapide), sans modifier la durée des cycles.|Только хост. От 1 (медленно) до 6 (быстро). Длительность цикла сохраняется.|호스트 전용. 1(느림)~6(빠름). 지속 시간은 유지됩니다.|ホスト専用。1（遅い）～6（速い）。継続時間は変わりません。|Solo anfitrión. De 1 (lenta) a 6 (rápida). No cambia la duración.
Weather/WindVariability|Weather wind boost|Renforcement du vent|Усиление ветра|날씨에 따른 풍속 증가|天候による風速補正|Aumento del viento|0 keeps mission speed, 0.5 is standard. Wind randomness affects direction only.|0 conserve la vitesse de mission, 0,5 est la valeur normale. Seule la direction est aléatoire.|0 сохраняет скорость миссии, 0,5 по умолчанию. Случайно меняется только направление.|0은 임무 풍속 유지, 0.5는 표준입니다. 바람 무작위성은 풍향에만 적용됩니다.|0 はミッション風速を維持し、0.5 が標準です。風のランダム度は風向のみに影響します。|0 conserva la velocidad de la misión y 0,5 es el valor normal. La aleatoriedad del viento solo afecta a la dirección.
Weather/TurbulenceMultiplier|Turbulence multiplier|Multiplicateur de turbulence|Множитель турбулентности|난기류 배율|乱気流の倍率|Multiplicador de turbulencia|Scales the higher of mission and weather turbulence.|Multiplie la plus forte turbulence entre mission et météo.|Умножает большее из значений турбулентности миссии и погоды.|임무와 날씨 중 큰 난기류 값에 적용합니다.|ミッションと天候のうち大きい乱気流の値に適用します。|Se aplica al mayor valor de turbulencia entre la misión y el tiempo.
Weather/MinConditions|Minimum cloud cover|Couverture minimale|Минимальная облачность|최소 운량|最小雲量|Nubosidad mínima
Weather/MaxConditions|Maximum cloud cover|Couverture maximale|Максимальная облачность|최대 운량|最大雲量|Nubosidad máxima
Weather/SeedMode|Weather seed (host)|Graine météo (hôte)|Сценарий погоды (хост)|날씨 시드 (호스트)|天候シード（ホスト）|Semilla del tiempo (anfitrión)
Weather/FixedSeed|Fixed seed (host)|Graine fixe (hôte)|Зерно генератора (хост)|고정 시드 (호스트)|固定シード（ホスト）|Semilla fija (anfitrión)
Weather/Quality|Lightweight cloud quality|Qualité des nuages légers|Качество лёгких облаков|경량 구름 품질|軽量雲の品質|Calidad de nubes ligeras|Ultra is costly. Sets sampling, resolution and temporal updates.|Ultra est coûteux. Ajuste échantillons, résolution et mises à jour temporelles.|Ультра требует больше ресурсов. Меняет шаги, разрешение и обновление.|샘플링, 해상도 및 시간축 갱신을 설정합니다. 최고는 부하가 높습니다.|サンプル数、解像度、時間方向の更新を設定します。最高は高負荷です。|Controla muestreo, resolución y actualizaciones temporales. Ultra exige más recursos.
Weather/CloudHalfResolution|Half resolution|Demi-résolution|Половинное разрешение|절반 해상도|半分の解像度|Mitad de resolución
Weather/CloudTemporalUpdate|Temporal updates|Mise à jour temporelle|Временное накопление|시간축 갱신|時間方向の更新|Actualización temporal
Weather/CloudSteps|Cloud ray steps|Pas de calcul des nuages|Шаги расчёта облаков|구름 광선 단계|雲のレイステップ数|Pasos de rayos en nubes
Weather/CloudFarSteps|Distant cloud steps|Pas des nuages lointains|Шаги дальних облаков|원거리 구름 단계|遠景の雲のステップ数|Pasos en nubes lejanas
Immersion/Enabled|Enable visual effects|Activer les effets visuels|Включить визуальные эффекты|시각 효과 활성화|視覚効果を有効化|Activar efectos visuales
Immersion/AirfieldLightsEnabled|Airfield lights|Feux d’aérodrome|Огни аэродрома|비행장 조명|飛行場の照明|Luces del aeródromo
Immersion/CityLightsEnabled|City lights|Éclairage urbain|Огни города|도시 조명|街の明かり|Luces urbanas
Immersion/ContrailsEnabled|Contrails|Traînées de condensation|Конденсационные следы|비행운|飛行機雲|Estelas de condensación|Jets and powered missiles in cold, moist air at altitude. Requires visual effects.|Avions à réaction et missiles en propulsion dans l’air froid et humide en altitude. Requiert les effets visuels.|За самолётами и ракетами с работающим двигателем в холодном влажном воздухе. Нужны визуальные эффекты.|높고 습한 저온 대기에서 제트기와 추진 중인 미사일에 나타납니다. 시각 효과가 필요합니다.|高空の低温多湿な空気中でジェット機と推進中のミサイルに発生します。視覚効果が必要です。|Se forman en reactores y misiles en propulsión a gran altitud con aire frío y húmedo. Requiere efectos visuales.
Immersion/VapourEnabled|Transonic vapour cone|Cône de condensation|Конус конденсации|천음속 수증기 원뿔|遷音速のベイパーコーン|Cono de vapor transónico
Immersion/ConeBrightness|Cone brightness|Luminosité du cône|Яркость конуса|원뿔 밝기|円錐の明るさ|Brillo del cono
Immersion/ConeDensity|Cone density|Densité du cône|Плотность конуса|원뿔 밀도|円錐の密度|Densidad del cono
Immersion/ConeSoftness|Cone softness|Douceur du cône|Мягкость конуса|원뿔 부드러움|円錐の柔らかさ|Suavidad del cono
Immersion/WingtipEnabled|Wingtip vortices|Tourbillons marginaux|Концевые вихри|날개 끝 와류|翼端渦|Vórtices de punta de ala
Immersion/WingtipHighG|High-G vortex boost|Renfort sous forte accélération|Усиление при перегрузке|고중력 와류 강화|高 G 時の渦の強調|Refuerzo de vórtices con G altas
Immersion/WingtipDensity|Vortex density|Densité des tourbillons|Плотность вихрей|와류 밀도|渦の密度|Densidad de vórtices
Immersion/WingtipWidth|Vortex width|Largeur des tourbillons|Ширина вихрей|와류 폭|渦の幅|Anchura de vórtices
Immersion/WingtipLife|Vortex lifetime (s)|Durée des tourbillons (s)|Время жизни вихрей (с)|와류 지속 시간 (초)|渦の寿命（秒）|Duración de vórtices (s)
Immersion/SkyOpticsEnabled|Halos, rainbows and meteors|Halos, arcs-en-ciel et météores|Гало, радуга и метеоры|광륜, 무지개와 유성|光輪、虹、流星|Halos, arcoíris y meteoros
Immersion/DustWakeEnabled|Low flight dust|Poussière en vol rasant|Пыль при низком полёте|저공 비행 먼지|低空飛行の砂ぼこり|Polvo en vuelo bajo
Immersion/ForestVariationEnabled|Forest variation|Variété des forêts|Разнообразие лесов|숲 변화|森林の変化|Variación forestal
Immersion/UnderbrushEnabled|Undergrowth|Sous-bois|Подлесок|하층 식생|下草|Sotobosque
Effects/CinematicEnabled|Colour grading|Étalonnage des couleurs|Цветокоррекция|색 보정|カラーグレーディング|Corrección de color
Effects/CinematicLook|Colour style|Style de couleur|Стиль цветокоррекции|색상 스타일|色調スタイル|Estilo de color
Effects/CinematicStrength|Grading strength|Intensité de l’étalonnage|Сила цветокоррекции|보정 강도|補正の強さ|Intensidad de corrección
Effects/CinematicBloom|Bloom|Halo lumineux|Свечение|블룸|ブルーム|Resplandor
Effects/CinematicVignette|Vignette|Vignettage|Виньетка|비네트|周辺減光|Viñeteado
Effects/CinematicGrain|Film grain|Grain argentique|Зернистость|필름 그레인|フィルム粒子|Grano de película
QoL/NightVisionLook|Night vision|Vision nocturne|Ночное видение|야간 투시|暗視|Visión nocturna
Hangar/Enabled|Enable hangar UI|Activer l’interface du hangar|Интерфейс ангара|격납고 UI 활성화|格納庫 UI を有効化|Activar interfaz del hangar
Hangar/HangarListStyle|Aircraft list|Liste des appareils|Список самолётов|항공기 목록|機体一覧|Lista de aeronaves
Hangar/WeaponPicker|Weapon selector|Sélecteur d’armes|Выбор вооружения|무기 선택기|兵装選択|Selector de armas
Hangar/WeaponPickerStyle|Weapon selector layout|Disposition du sélecteur|Вид списка вооружения|무기 선택기 배치|兵装選択のレイアウト|Diseño del selector
Hangar/WeaponSlots|Weapon bar and pylons|Barre d’armes et pylônes|Панель оружия и пилоны|무기 바와 장착점|兵装バーとパイロン|Barra y pilones
Hangar/PylonLabels|Pylon label position|Position des étiquettes|Положение меток пилонов|장착점 이름 위치|パイロン名の位置|Posición de etiquetas
HUD/MissileLines|Missile guidance lines|Lignes de guidage des missiles|Линии наведения ракет|미사일 유도선|ミサイル誘導線|Líneas de guiado
Autopilot/CinematicCamera|Cinematic camera|Caméra cinéma|Кинокамера|시네마틱 카메라|シネマカメラ|Cámara cinematográfica
TerrainGrid/Enabled|Terrain grid|Grille du relief|Сетка рельефа|지형 격자|地形グリッド|Cuadrícula del terreno
TerrainGrid/Opacity|Grid opacity|Opacité de la grille|Непрозрачность сетки|격자 불투명도|グリッドの不透明度|Opacidad de cuadrícula
TerrainGrid/Glow|Line glow|Halo des lignes|Свечение линий|선 발광|線の発光|Brillo de líneas
TerrainGrid/RadiusKm|Scan radius (km)|Rayon de balayage (km)|Радиус обзора (км)|스캔 반경 (km)|走査半径 (km)|Radio de exploración (km)
TerrainGrid/RidgeOutline|Ridge outlines|Contours des crêtes|Контуры хребтов|능선 윤곽|稜線の輪郭|Contornos de crestas
TerrainGrid/LineWidth|Line width|Épaisseur des lignes|Толщина линий|선 두께|線幅|Grosor de línea
TerrainGrid/Colour|Grid colour|Couleur de la grille|Цвет сетки|격자 색상|グリッドの色|Color de cuadrícula
TerrainGrid/ToggleKey|Toggle key|Touche de bascule|Клавиша переключения|전환 키|切り替えキー|Tecla de activación|Enter a single key such as K or Space. F1 and Esc are reserved.|Saisir une touche comme K ou Space. F1 et Échap sont réservées.|Введите одну клавишу, например K или Space. F1 и Esc зарезервированы.|K 또는 Space 같은 키 하나를 입력하세요. F1과 Esc는 예약되어 있습니다.|K や Space などキーを1つ入力します。F1 と Esc は予約済みです。|Escribe una tecla como K o Space. F1 y Esc están reservadas.
Weather/WeatherCommand|Weather action|Commande météo|Сменить погоду|날씨 변경|天候の操作|Acción meteorológica|Host only, during a mission. Resume mission weather to exit manual control.|Hôte en mission uniquement. Reprendre la météo pour quitter le mode manuel.|Только для хоста в миссии. Верните погоду миссии для выхода из ручного режима.|임무 중 호스트 전용. 수동 제어를 끝내려면 임무 날씨로 복귀하세요.|ミッション中のホスト専用です。ミッションの天候に戻すと手動制御を終了します。|Solo el anfitrión durante la misión. Vuelve al tiempo de la misión para salir del control manual.
Weather/NativeCloudEdges|Native cloud edge quality|Bords des nuages natifs|Края штатных облаков|기본 구름 경계 품질|標準の雲の輪郭品質|Bordes de nubes nativas|Ultra costs more. Compatibility disables cloud depth and local haze.|Ultra est coûteux. Compatibilité coupe profondeur et brume locale.|Ультра повышает нагрузку. Совместимость отключает глубину облаков и местную дымку.|최고는 부하가 높습니다. 호환 모드는 구름 깊이와 국지 연무를 끕니다.|最高は高負荷です。互換モードは雲の深度と局所的なかすみを無効にします。|Ultra exige más recursos. Compatibilidad desactiva la profundidad de nubes y la bruma local.
Weather/NativeCloudMarch|Native cloud ray steps|Pas des nuages natifs|Шаги штатных облаков|기본 구름 광선 단계|標準の雲のレイステップ数|Pasos en nubes nativas|Performance reduces distant samples.|Performance réduit les échantillons lointains.|Быстрый режим упрощает дальние облака.|성능 모드는 원거리 샘플을 줄입니다.|性能優先では遠景のサンプル数を減らします。|Rendimiento reduce las muestras a distancia.
Weather/NativeCloudShadow|Cloud shadow updates|Actualisation des ombres|Обновление теней облаков|구름 그림자 갱신|雲の影の更新|Actualización de sombras|Reduce full shadow map checks in stable weather.|Réduit les contrôles des ombres par temps stable.|Реже проверять карту теней при стабильной погоде.|날씨가 안정적일 때 전체 그림자 맵 검사를 줄입니다.|天候が安定しているときに影マップ全体の確認を減らします。|Reduce las comprobaciones del mapa de sombras con tiempo estable.
Weather/CloudLighting|Cloud lighting|Éclairage des nuages|Освещение облаков|구름 조명|雲の照明|Iluminación de nubes|Reduce bright tops and deepen shadows on native clouds.|Atténue les sommets et renforce les ombres des nuages natifs.|Приглушает вершины и углубляет тени штатных облаков.|기본 구름 윗부분의 밝기를 줄이고 그림자를 짙게 합니다.|標準の雲の上部の明るさを抑え、影を深くします。|Atenúa las cimas y acentúa las sombras de las nubes nativas.
Weather/CloudRelief|Cloud volume|Relief des nuages|Объём облаков|구름 입체감|雲の立体感|Volumen de las nubes|Adjust native cloud shape and erosion.|Ajuste la forme et l’érosion des nuages natifs.|Меняет профиль и края штатных облаков.|기본 구름의 형태와 침식 정도를 조정합니다.|標準の雲の形状と侵食を調整します。|Ajusta la forma y la erosión de las nubes nativas.
Weather/RegionalClouds|Regional cloud gaps|Éclaircies locales|Локальные просветы|지역별 구름 틈|局地的な晴れ間|Claros regionales|Native clouds in automatic weather and dry cloudy presets. Zero disables gaps.|Nuages natifs en météo automatique ou préréglages nuageux secs. Zéro désactive les éclaircies.|Для стандартных облаков в автоматическом режиме и облачной погоде без осадков. 0 отключает просветы.|기본 체적 구름에 적용됩니다. 자동 날씨와 수동 구름 조금, 구름 많음, 흐림을 지원합니다. 0은 끔입니다.|標準の雲に適用します。自動天候と手動の雲少なめ、雲多め、曇天に対応。0 で無効です。|Abre claros en nubes nativas en modo automático y en los tres ajustes manuales de nubosidad. 0 los desactiva.
Weather/SkyScattering|Sky scattering|Diffusion atmosphérique|Рассеяние света|하늘 산란|空の散乱|Dispersión del cielo|Native clouds. Adjusts sky and solar glow with altitude. Set to zero to disable.|Nuages natifs. Ajuste ciel et halo solaire selon l’altitude. Zéro désactive.|Штатные облака. Меняет небо и ореол солнца с высотой. Ноль отключает.|기본 구름에서 고도에 따라 하늘과 햇무리를 조정합니다. 0은 끔입니다.|標準の雲で高度に応じて空と太陽の光を調整します。0 で無効です。|Ajusta el cielo y el halo solar según la altitud con nubes nativas. 0 lo desactiva.
Weather/DistanceHaze|Aerial perspective|Perspective atmosphérique|Воздушная перспектива|대기 원근감|空気遠近法|Perspectiva aérea
Weather/NativeCloudDiagnostics|Cloud profiling|Mesure des performances|Диагностика облаков|구름 성능 측정|雲の負荷計測|Medición de nubes|Ten-second samples. Disable after testing to save resources.|Mesure sur dix secondes. Désactiver après le test.|Выборки по 10 секунд. Для экономии ресурсов отключите после теста.|10초간 측정합니다. 테스트 후 꺼서 자원을 절약하세요.|10秒間計測します。確認後は負荷軽減のためオフにしてください。|Mide durante 10 s. Desactiva después de la prueba para ahorrar recursos.
Weather/NativeCloudReport|Cloud performance|Performances des nuages|Статистика облаков|구름 성능|雲の性能|Rendimiento de nubes
Weather/ShaftStrength|Shaft intensity|Intensité des rayons|Яркость лучей|햇살 강도|光芒の強さ|Intensidad de rayos
Weather/ShaftReach|Shaft reach|Portée des rayons|Длина лучей|햇살 거리|光芒の長さ|Alcance de rayos
Weather/ShaftSoftness|Shaft softness|Douceur des rayons|Мягкость лучей|햇살 부드러움|光芒の柔らかさ|Suavidad de rayos
Weather/ShaftOcclusion|Cloud occlusion|Occultation par les nuages|Затенение лучей|구름 차광|雲による遮光|Oclusión de nubes
Weather/CloudShadowsEnabled|Lightweight cloud shadows|Ombres des nuages légers|Тени лёгких облаков|경량 구름 그림자|軽量雲の影|Sombras de nubes ligeras
Immersion/TerrainReuse|Vegetation window reuse|Réutilisation du terrain|Кэш растительности|식생 영역 재사용|植生領域の再利用|Reutilizar área de vegetación|Reduce repeated vegetation updates at grid boundaries.|Limite les mises à jour de la végétation en bordure de cellule.|Сокращает повторные обновления растительности на границах ячеек.|격자 경계에서 식생 갱신 반복을 줄입니다.|グリッド境界での植生の重複更新を減らします。|Reduce las actualizaciones repetidas en los límites de la cuadrícula.
Immersion/VaporBudget|Native vapor optimization|Optimisation de la vapeur|Оптимизация конденсации|기본 수증기 최적화|標準の水蒸気の最適化|Optimizar vapor nativo|Skip unused curves and particles replaced by this pack.|Évite les calculs inutiles et les particules déjà remplacées.|Пропускает лишние расчёты и частицы, заменённые модом.|사용하지 않는 곡선과 모드로 대체된 입자를 건너뜁니다.|未使用の曲線とこのパックが置き換えた粒子を省略します。|Omite curvas sin usar y partículas sustituidas por Dawn.
Weather/AuxiliaryClouds|Auxiliary camera clouds|Nuages des vues auxiliaires|Облака доп. камер|보조 카메라 구름|補助カメラの雲|Nubes en cámaras auxiliares|Reduce distant cloud samples in small views. Preserves zoom and refresh rate. Disabled with stock ray steps.|Réduit les échantillons lointains des petites vues. Conserve le zoom et la fréquence. Inactif avec le pas par défaut.|Уменьшает число выборок вдали на малых экранах. Сохраняет зум и частоту. Не влияет на штатный шаг.|작은 화면에서 원거리 샘플을 줄입니다. 확대와 갱신 빈도는 유지합니다. 기본 광선 단계에서는 꺼집니다.|小画面の遠景サンプルを減らし、倍率と更新頻度は維持します。標準ステップでは無効です。|Reduce muestras lejanas en vistas pequeñas. Mantiene zoom y frecuencia. Se desactiva con los pasos originales.
Immersion/WorldDetailEnabled|Nearby ground detail|Détails au sol proches|Детали вблизи|근거리 지면 묘사|近景の地表詳細|Detalle del suelo cercano|Requires visual effects. Adds shrubs, rocks and fallen trees.|Requiert les effets visuels. Ajoute arbustes, rochers et arbres tombés.|Требует визуальных эффектов. Добавляет кусты, камни и упавшие деревья.|시각 효과가 필요합니다. 관목, 바위 및 쓰러진 나무를 추가합니다.|視覚効果が必要です。低木、岩、倒木を追加します。|Requiere efectos visuales. Añade arbustos, rocas y árboles caídos.
性能|Performance|Performance|Скорость|성능|性能|Rendimiento
均衡|Balanced|Équilibré|Баланс|균형|バランス|Equilibrado
画质|Quality|Qualité|Качество|품질|画質|Calidad
导出诊断|Export report|Exporter|Отчёт|보고서 내보내기|レポート出力|Exportar informe
恢复默认|Reset all|Réinitialiser|Сбросить|모두 초기화|全てリセット|Restablecer
确认全部重置|Confirm reset|Confirmer|Подтвердить|초기화 확인|リセットを確定|Confirmar
将备份并重置全部拂晓设置。6 秒后取消。|Back up and reset all Dawn settings except language? Expires in 6 s.|Sauvegarder et réinitialiser Dawn sauf la langue ? Annulation dans 6 s.|Сохранить копию и сбросить Dawn, кроме языка? Отмена через 6 с.|언어를 제외한 Dawn 설정을 백업 후 초기화할까요? 6초 안에 확인하세요.|言語以外の Dawn 設定をバックアップしてリセットしますか？6秒以内に確定してください。|¿Crear copia y restablecer Dawn salvo el idioma? Confirma en 6 s.
操作失败，请检查文件权限。|Operation failed. Check permissions. |Échec. Vérifiez les droits d’accès. |Ошибка. Проверьте права доступа. |작업 실패. 권한을 확인하세요. |操作失敗。権限を確認してください。|Error. Comprueba los permisos. 
已恢复默认，重启后全部生效。原配置备份在 config 文件夹。|Defaults restored. Restart to finish. Backup in config.|Réglages réinitialisés. Redémarrez. Copie dans config.|Настройки сброшены. Перезапустите игру. Копия в config.|기본값 복원 완료. 재시작하세요. 백업은 config에 있습니다.|初期設定に戻しました。再起動してください。バックアップは config にあります。|Valores restaurados. Reinicia para terminar. Copia en config.
已保存至 BepInEx/|Saved to BepInEx/|Enregistré dans BepInEx/|Сохранено в BepInEx/|저장 위치 BepInEx/|保存先 BepInEx/|Guardado en BepInEx/
已应用|Applied · |Appliqué · |Применено · |적용됨 · |適用済み · |Aplicado · 
档，可继续微调。|. Adjust as needed.|. Ajustez si besoin.|. Можно настроить вручную.|. 필요에 따라 조정하세요.|。必要に応じて調整してください。|. Ajusta según necesites.
诊断已关闭|Profiling off|Mesure désactivée|Диагностика выключена|측정 꺼짐|計測オフ|Medición desactivada
等待任务内的原版体积云|Waiting for native clouds|En attente des nuages natifs|Ожидание штатных облаков|기본 구름 대기 중|標準の雲を待機中|Esperando nubes nativas
录入单键|Bind a key|Associer une touche|Назначить клавишу|키 지정|キー割り当て|Asignar tecla
（重新录入）| (rebind)| (modifier)| (изменить)| (재지정)|（再設定）| (reasignar)
等待按键（点击取消）|Press a key (click to cancel)|Appuyez sur une touche (clic pour annuler)|Нажмите клавишу (щелчок для отмены)|키를 누르세요 (클릭하여 취소)|キーを押す（クリックで取消）|Pulsa una tecla (clic para cancelar)
清除|Clear|Effacer|Убрать|지우기|解除|Borrar
保存键名|Save key|Enregistrer|Сохранить|키 저장|キー保存|Guardar tecla
请输入一个键名，例如 K、F8 或 Space。|Enter K, F8 or Space, for example.|Exemples de touches — K, F8, Space.|Примеры клавиш — K, F8, Space.|예를 들어 K, F8 또는 Space를 입력하세요.|K、F8、Space などを入力してください。|Escribe K, F8 o Space, por ejemplo.
未绑定，可输入键名|Unbound. Enter a key name.|Saisissez une touche.|Введите имя клавиши.|지정 안 됨. 키 이름을 입력하세요.|未設定です。キー名を入力してください。|Sin asignar. Escribe el nombre de una tecla.
已绑定 |Bound to |Touche |Клавиша |지정된 키 |設定キー |Asignada a 
重新检查|Recheck|Revérifier|Проверить|다시 확인|再確認|Verificar
已复制|Copied|Copié|Скопировано|복사됨|コピー済み|Copiado
复制诊断信息|Copy diagnostics|Copier le diagnostic|Копировать отчёт|진단 복사|診断をコピー|Copiar diagnóstico
 重启游戏后生效。| Restart required.| Redémarrage requis.| Нужен перезапуск.| 재시작이 필요합니다.| 再起動が必要です。| Requiere reiniciar.
仅限低配体积云。|Lightweight clouds only.|Nuages légers uniquement.|Только для лёгких облаков.|경량 구름 전용입니다.|軽量雲専用です。|Solo para nubes ligeras.
需要开启海浪与海面光影。|Requires waves and ocean lighting.|Nécessite les vagues et l’éclairage de l’océan.|Требует волн и освещения океана.|파도와 해양 조명이 필요합니다.|波と海面の照明が必要です。|Requiere olas e iluminación del océano.
需要开启太阳光束。|Requires sun shafts.|Nécessite les rayons de soleil.|Требует солнечных лучей.|햇살이 필요합니다.|光芒が必要です。|Requiere rayos de sol.
需要开启纯美化总开关。|Requires visual effects.|Nécessite les effets visuels.|Требует визуальных эффектов.|시각 효과가 필요합니다.|視覚効果が必要です。|Requiere efectos visuales.
需要开启机库美化。|Requires hangar UI.|Nécessite l’interface du hangar.|Требует интерфейса ангара.|격납고 UI가 필요합니다.|格納庫 UI が必要です。|Requiere la interfaz del hangar.";
    }
}
