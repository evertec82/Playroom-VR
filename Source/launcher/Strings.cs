// PlayroomNative launcher texts in English, Italian, Russian, French and Spanish. License: GPL-2.0-only (see LICENSE).
// L.S("key") gives the text in the chosen language, English when a translation is missing, or the key itself when the
// key is unknown (so plain names, such as game language names, can be used as keys).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlayroomNative
{
    static class L
    {
        public static readonly string[] Codes = { "en", "it", "ru", "fr", "es" };
        public static readonly string[] Names = { "English", "Italiano", "Русский", "Français", "Español" };
        static int index;

        public static string Code { get { return Codes[index]; } }

        // "auto" follows Windows' display language; any other unknown value gives English.
        public static void Use(string setting)
        {
            var code = (setting ?? "").Trim().ToLowerInvariant();
            if (code == "" || code == "auto") code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            index = Math.Max(0, Array.IndexOf(Codes, code));
        }

        public static string S(string key)
        {
            string[] texts;
            if (!Texts.TryGetValue(key, out texts)) return key;
            return index < texts.Length && !string.IsNullOrEmpty(texts[index]) ? texts[index] : texts[0];
        }

        public static string F(string key, params object[] values)
        {
            return string.Format(CultureInfo.CurrentCulture, S(key), values);
        }

        //                                                   English, Italiano, Русский, Français, Español
        static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            // Window and navigation
            { "app.subtitle", new[] { "Unofficial PC port, played from your own dump", "Port PC non ufficiale, dal tuo dump", "Неофициальный порт для ПК из вашего дампа", "Portage PC non officiel, depuis votre propre dump", "Port no oficial para PC, desde tu propio dump" } },
            { "nav.home", new[] { "Play", "Gioca", "Играть", "Jouer", "Jugar" } },
            { "nav.graphics", new[] { "Graphics", "Grafica", "Графика", "Graphismes", "Gráficos" } },
            { "nav.controls", new[] { "Controls", "Controlli", "Управление", "Commandes", "Controles" } },
            { "nav.advanced", new[] { "Advanced", "Avanzate", "Дополнительно", "Avancé", "Avanzado" } },
            { "nav.about", new[] { "About", "Info", "О программе", "À propos", "Acerca de" } },
            { "ui.language", new[] { "Language", "Lingua", "Язык", "Langue", "Idioma" } },
            { "ui.fullscreen", new[] { "Full screen", "Schermo intero", "Во весь экран", "Plein écran", "Pantalla completa" } },
            { "ui.windowed", new[] { "Window", "Finestra", "В окне", "Fenêtre", "Ventana" } },
            { "ui.save", new[] { "Save", "Salva", "Сохранить", "Enregistrer", "Guardar" } },
            { "ui.close", new[] { "Close", "Chiudi", "Закрыть", "Fermer", "Cerrar" } },
            { "ui.saved", new[] { "Settings saved.", "Impostazioni salvate.", "Настройки сохранены.", "Réglages enregistrés.", "Ajustes guardados." } },
            { "ui.saveError", new[] { "Cannot save the settings: ", "Impossibile salvare le impostazioni: ", "Не удалось сохранить настройки: ", "Impossible d'enregistrer les réglages : ", "No se pueden guardar los ajustes: " } },

            // Home
            { "home.play", new[] { "PLAY", "GIOCA", "ИГРАТЬ", "JOUER", "JUGAR" } },
            { "home.starting", new[] { "Starting...", "Avvio...", "Запуск...", "Démarrage...", "Iniciando..." } },
            { "home.running", new[] { "Running...", "In esecuzione...", "Игра запущена...", "En cours...", "En ejecución..." } },
            { "home.convert", new[] { "Convert", "Converti", "Конвертировать", "Convertir", "Convertir" } },
            { "home.update", new[] { "Update", "Aggiorna", "Обновить", "Mettre à jour", "Actualizar" } },
            { "home.dump", new[] { "Your dump", "Il tuo dump", "Ваш дамп", "Votre dump", "Tu dump" } },
            { "home.folder", new[] { "Folder...", "Cartella...", "Папка...", "Dossier...", "Carpeta..." } },
            { "home.saves", new[] { "Saves", "Salvataggi", "Сохранения", "Sauvegardes", "Partidas" } },
            { "home.logs", new[] { "Logs", "Log", "Журналы", "Journaux", "Registros" } },
            { "home.dumpTip", new[] { "Your dump folder (with eboot.bin and sce_sys), or its .zar archive. It is only read.", "La cartella del tuo dump (con eboot.bin e sce_sys) o il suo archivio .zar. Viene solo letta.", "Папка вашего дампа (с eboot.bin и sce_sys) или его архив .zar. Только чтение.", "Le dossier de votre dump (avec eboot.bin et sce_sys) ou son archive .zar. Il est seulement lu.", "La carpeta de tu dump (con eboot.bin y sce_sys) o su archivo .zar. Solo se lee." } },
            { "home.ready", new[] { "Converted game ready ({0}).", "Gioco convertito pronto ({0}).", "Игра сконвертирована ({0}).", "Jeu converti prêt ({0}).", "Juego convertido listo ({0})." } },
            { "home.found", new[] { "Dump found. Press Convert to build the game (10-30 minutes the first time).", "Dump trovato. Premi Converti per preparare il gioco (10-30 minuti la prima volta).", "Дамп найден. Нажмите «Конвертировать» (10-30 минут в первый раз).", "Dump trouvé. Appuyez sur Convertir pour préparer le jeu (10 à 30 minutes la première fois).", "Dump encontrado. Pulsa Convertir para preparar el juego (10-30 minutos la primera vez)." } },
            { "home.dumpProblem", new[] { "Dump: ", "Dump: ", "Дамп: ", "Dump : ", "Dump: " } },
            { "home.card", new[] { "Graphics card: {0}", "Scheda video: {0}", "Видеокарта: {0}", "Carte graphique : {0}", "Tarjeta gráfica: {0}" } },
            { "home.dlssOk", new[] { "NVIDIA DLSS available (Graphics page).", "NVIDIA DLSS disponibile (pagina Grafica).", "NVIDIA DLSS доступен (раздел «Графика»).", "NVIDIA DLSS disponible (page Graphismes).", "NVIDIA DLSS disponible (página Gráficos)." } },
            { "home.noDlss", new[] { "The game runs normally on this card with its own antialiasing. DLSS needs an NVIDIA RTX card; AMD FSR 2 and 3 are coming soon.", "Su questa scheda il gioco funziona normalmente con il suo antialiasing. Il DLSS richiede una NVIDIA RTX; AMD FSR 2 e 3 arriveranno presto.", "На этой карте игра работает как обычно, со своим сглаживанием. DLSS требует NVIDIA RTX; AMD FSR 2 и 3 скоро появятся.", "Le jeu fonctionne normalement sur cette carte avec son propre anticrénelage. Le DLSS demande une NVIDIA RTX ; AMD FSR 2 et 3 arrivent bientôt.", "El juego funciona normalmente en esta tarjeta con su propio antialiasing. DLSS necesita una NVIDIA RTX; AMD FSR 2 y 3 llegarán pronto." } },
            { "home.gtx", new[] { "GTX mode: this card has no RT cores, so ray tracing is computed in the game's shaders.", "Modalità GTX: questa scheda non ha RT core, quindi il ray tracing è calcolato negli shader del gioco.", "Режим GTX: у карты нет RT-ядер, трассировка лучей считается в шейдерах игры.", "Mode GTX : cette carte n'a pas de cœurs RT, le ray tracing est calculé dans les shaders du jeu.", "Modo GTX: esta tarjeta no tiene núcleos RT, así que el trazado de rayos se calcula en los shaders del juego." } },
            { "home.padsTitle", new[] { "Xbox and other controllers", "Pad Xbox e altri controller", "Xbox и другие геймпады", "Manettes Xbox et autres", "Mandos de Xbox y otros" } },
            { "home.pads", new[] {
                "Tilt: hold Back (View) and push the right stick, or press Back + R3 once to tilt with the right stick alone.\r\nTouchpad swipe: hold Back and flick the left stick.\r\nTouchpad button: Back. The last controller you use plays.",
                "Inclinare: tieni Back (View) e spingi la levetta destra, oppure premi una volta Back + R3 per inclinare solo con la levetta destra.\r\nSwipe sul touchpad: tieni Back e dai un colpetto alla levetta sinistra.\r\nTasto touchpad: Back. Gioca l'ultimo pad che usi.",
                "Наклон: удерживайте Back (View) и двигайте правый стик или нажмите Back + R3, чтобы наклонять одним правым стиком.\r\nСвайп по тачпаду: удерживайте Back и резко двиньте левый стик.\r\nКнопка тачпада: Back. Играет последний использованный геймпад.",
                "Incliner : maintenez Back (View) et poussez le stick droit, ou appuyez une fois sur Back + R3 pour incliner avec le stick droit seul.\r\nGlisser sur le pavé tactile : maintenez Back et donnez un coup de stick gauche.\r\nBouton du pavé tactile : Back. La dernière manette utilisée joue.",
                "Inclinar: mantén Back (View) y empuja el stick derecho, o pulsa una vez Back + R3 para inclinar solo con el stick derecho.\r\nDeslizar en el panel táctil: mantén Back y mueve rápido el stick izquierdo.\r\nBotón del panel táctil: Back. Juega el último mando que uses." } },
            { "dialog.dumpFolder", new[] { "Folder of your decrypted Astro's Playroom dump (PPSA01325, with eboot.bin and sce_sys)", "Cartella del tuo dump decriptato di Astro's Playroom (PPSA01325, con eboot.bin e sce_sys)", "Папка вашего расшифрованного дампа Astro's Playroom (PPSA01325, с eboot.bin и sce_sys)", "Dossier de votre dump déchiffré d'Astro's Playroom (PPSA01325, avec eboot.bin et sce_sys)", "Carpeta de tu dump descifrado de Astro's Playroom (PPSA01325, con eboot.bin y sce_sys)" } },
            { "dialog.zar", new[] { "Your Astro's Playroom dump packed as a .zar archive (PPSA01325)", "Il tuo dump di Astro's Playroom in un archivio .zar (PPSA01325)", "Ваш дамп Astro's Playroom в архиве .zar (PPSA01325)", "Votre dump d'Astro's Playroom en archive .zar (PPSA01325)", "Tu dump de Astro's Playroom en un archivo .zar (PPSA01325)" } },
            { "convert.title", new[] { "Converting Astro's Playroom", "Conversione di Astro's Playroom", "Конвертация Astro's Playroom", "Conversion d'Astro's Playroom", "Convirtiendo Astro's Playroom" } },
            { "convert.done", new[] { "Done: press Play.", "Fatto: premi Gioca.", "Готово: нажмите «Играть».", "Terminé : appuyez sur Jouer.", "Listo: pulsa Jugar." } },
            { "convert.failed", new[] { "The conversion did not finish (see the lines above).", "La conversione non è finita (vedi le righe sopra).", "Конвертация не завершилась (см. строки выше).", "La conversion n'a pas abouti (voir les lignes ci-dessus).", "La conversión no terminó (mira las líneas de arriba)." } },
            { "convert.missingInstaller", new[] { "install.ps1 is missing beside PlayroomNative.exe.", "Manca install.ps1 accanto a PlayroomNative.exe.", "Рядом с PlayroomNative.exe нет install.ps1.", "install.ps1 manque à côté de PlayroomNative.exe.", "Falta install.ps1 junto a PlayroomNative.exe." } },
            { "play.logHint", new[] { "The log is in the Logs folder.", "Il log è nella cartella Logs.", "Журнал находится в папке Logs.", "Le journal est dans le dossier Logs.", "El registro está en la carpeta Logs." } },

            // Graphics
            { "g.vrMode", new[] { "VR mode (OpenXR 6DoF stereo)", "Modalità VR (stereo OpenXR 6DoF)", "Режим VR (стерео OpenXR 6DoF)", "Mode VR (stéréo OpenXR 6DoF)", "Modo VR (estéreo OpenXR 6DoF)" } },
            { "g.vrMode.d", new[] { "Play in your VR headset with 6DoF head tracking and tracked hands.", "Gioca nel visore VR con tracciamento 6DoF della testa e delle mani.", "Играйте в VR-шлеме с отслеживанием головы и рук (6DoF).", "Jouez dans votre casque VR avec suivi 6DoF de la tête et des mains.", "Juega en tu visor VR con seguimiento 6DoF de cabeza y manos." } },
            { "g.vrEyeWidth", new[] { "VR per-eye resolution", "Risoluzione VR per occhio", "Разрешение VR на глаз", "Résolution VR par œil", "Resolución VR por ojo" } },
            { "g.vrEyeWidth.auto", new[] { "Auto (headset default)", "Auto (predefinita visore)", "Авто (по умолчанию шлема)", "Auto (par défaut du casque)", "Auto (predeterminada del visor)" } },
            { "g.vrEyeWidth.d", new[] { "OpenXR swapchain width per eye. Higher gives sharper VR at higher GPU cost.", "Larghezza swapchain OpenXR per occhio. Valori più alti aumentano la nitidezza VR e il carico GPU.", "Ширина OpenXR-буфера на один глаз. Выше — чётче изображение и выше нагрузка на GPU.", "Largeur OpenXR par œil. Plus élevé = image VR plus nette et charge GPU plus forte.", "Ancho OpenXR por ojo. Mayor valor da más nitidez VR a mayor coste de GPU." } },
            { "g.vrMirror", new[] { "Desktop stereo mirror window", "Finestra specchio stereo sul desktop", "Окно стерео-зеркала на рабочем столе", "Fenêtre miroir stéréo sur le bureau", "Ventana espejo estéreo en el escritorio" } },
            { "g.vrFg", new[] { "VR Frame Generation (OFXR)", "Frame Generation VR (OFXR)", "Генерация кадров VR (OFXR)", "Génération d'images VR (OFXR)", "Generación de fotogramas VR (OFXR)" } },
            { "g.vrFg.d", new[] { "Synthesizes intermediate stereo headset frames using optical flow (OFXR layer).", "Genera fotogrammi stereo intermedi per il visore tramite flusso ottico (layer OFXR).", "Создаёт промежуточные стереокадры для шлема с помощью оптического потока (слой OFXR).", "Génère des images stéréo intermédiaires pour le casque par flux optique (couche OFXR).", "Genera fotogramas estéreo intermedios para el visor mediante flujo óptico (capa OFXR)." } },
            { "g.vrFgMult", new[] { "Frame gen multiplier", "Moltiplicatore frame gen", "Множитель генерации", "Multiplicateur FG", "Multiplicador FG" } },
            { "g.vrFgQual", new[] { "Optical-flow quality", "Qualità flusso ottico", "Качество оптического потока", "Qualité du flux optique", "Calidad de flujo óptico" } },
            { "g.vrFgRes", new[] { "Flow resolution scale", "Scala risoluzione flusso", "Разрешение потока", "Échelle du flux", "Escala de resolución de flujo" } },
            { "g.vrFgOverlay", new[] { "Show OFXR performance overlay", "Mostra overlay prestazioni OFXR", "Показать оверлей производительности OFXR", "Afficher l'overlay de performances OFXR", "Mostrar superposición de rendimiento OFXR" } },
            { "home.playVr", new[] { "Play VR", "Gioca VR", "Играть VR", "Jouer en VR", "Jugar VR" } },
            { "home.vrQuick", new[] { "VR Mode (OpenXR)", "Modalità VR (OpenXR)", "Режим VR (OpenXR)", "Mode VR (OpenXR)", "Modo VR (OpenXR)" } },
            { "g.resolution", new[] { "Resolution", "Risoluzione", "Разрешение", "Résolution", "Resolución" } },
            { "g.resolution.d", new[] { "2560x1440 or more makes the game render at 4K. Type WIDTHxHEIGHT for another size.", "Da 2560x1440 in su il gioco disegna in 4K. Scrivi LARGHEZZAxALTEZZA per un'altra misura.", "При 2560x1440 и выше игра рисует в 4K. Введите ШИРИНАxВЫСОТА для другого размера.", "À partir de 2560x1440, le jeu dessine en 4K. Tapez LARGEURxHAUTEUR pour une autre taille.", "Desde 2560x1440 el juego dibuja en 4K. Escribe ANCHOxALTO para otro tamaño." } },
            { "g.window", new[] { "Window mode", "Modalità finestra", "Режим окна", "Mode d'affichage", "Modo de ventana" } },
            { "g.window.d", new[] { "F11 switches full screen while the game runs.", "F11 passa a schermo intero mentre giochi.", "F11 переключает полноэкранный режим во время игры.", "F11 bascule en plein écran pendant le jeu.", "F11 cambia a pantalla completa durante el juego." } },
            { "g.fps", new[] { "Frame rate limit", "Limite FPS", "Ограничение FPS", "Limite d'images", "Límite de FPS" } },
            { "g.fps.d", new[] { "The game speed follows real time at any limit.", "La velocità del gioco segue il tempo reale con qualsiasi limite.", "Скорость игры соответствует реальному времени при любом ограничении.", "La vitesse du jeu suit le temps réel quelle que soit la limite.", "La velocidad del juego sigue el tiempo real con cualquier límite." } },
            { "g.vsync", new[] { "VSync", "VSync", "VSync", "VSync", "VSync" } },
            { "g.upscale", new[] { "Upscale type", "Tipo di upscaling", "Тип масштабирования", "Type de mise à l'échelle", "Tipo de escalado" } },
            { "g.dlssMode", new[] { "DLSS mode", "Modalità DLSS", "Режим DLSS", "Mode DLSS", "Modo DLSS" } },
            { "g.dlssMode.d", new[] { "Quality and Ultra Performance are tested; Balanced and Performance are experimental.", "Quality e Ultra Performance sono provati; Balanced e Performance sono sperimentali.", "Quality и Ultra Performance проверены; Balanced и Performance экспериментальные.", "Quality et Ultra Performance sont testés ; Balanced et Performance sont expérimentaux.", "Quality y Ultra Performance están probados; Balanced y Performance son experimentales." } },
            { "g.filter", new[] { "Output filter", "Filtro di uscita", "Фильтр вывода", "Filtre de sortie", "Filtro de salida" } },
            { "g.filter.d", new[] { "For when the window is larger than the game's image.", "Per quando la finestra è più grande dell'immagine del gioco.", "Когда окно больше изображения игры.", "Quand la fenêtre est plus grande que l'image du jeu.", "Para cuando la ventana es más grande que la imagen del juego." } },
            { "g.hdr", new[] { "HDR output (when the display supports it)", "Uscita HDR (se lo schermo la supporta)", "Вывод HDR (если дисплей поддерживает)", "Sortie HDR (si l'écran la prend en charge)", "Salida HDR (si la pantalla la admite)" } },
            { "g.stretch", new[] { "Stretch to the window", "Adatta alla finestra", "Растянуть на окно", "Étirer à la fenêtre", "Estirar a la ventana" } },
            { "g.indicator", new[] { "Hide NVIDIA's \"DLSS\" text in games (switched on in Windows)", "Nascondi la scritta \"DLSS\" di NVIDIA nei giochi (accesa in Windows)", "Скрыть надпись NVIDIA «DLSS» в играх (включена в Windows)", "Masquer le texte « DLSS » de NVIDIA dans les jeux (activé dans Windows)", "Ocultar el texto «DLSS» de NVIDIA en los juegos (activado en Windows)" } },
            { "g.indicator.off", new[] { "NVIDIA's DLSS indicator is off.", "L'indicatore DLSS di NVIDIA è spento.", "Индикатор DLSS от NVIDIA выключен.", "L'indicateur DLSS de NVIDIA est désactivé.", "El indicador DLSS de NVIDIA está apagado." } },
            { "g.indicator.d", new[] { "Set by the NVIDIA app, Profile Inspector or DLSS Swapper for every game. Windows asks for administrator rights once.", "Lo accendono l'app NVIDIA, Profile Inspector o DLSS Swapper per tutti i giochi. Windows chiede i permessi di amministratore una volta.", "Включается приложением NVIDIA, Profile Inspector или DLSS Swapper для всех игр. Windows один раз запросит права администратора.", "Activé par l'application NVIDIA, Profile Inspector ou DLSS Swapper pour tous les jeux. Windows demande une fois les droits d'administrateur.", "Lo activan la app de NVIDIA, Profile Inspector o DLSS Swapper para todos los juegos. Windows pide permisos de administrador una vez." } },
            { "res.auto", new[] { "Follow the display", "Come lo schermo", "Как у дисплея", "Comme l'écran", "Como la pantalla" } },
            { "win.windowed", new[] { "Windowed", "In finestra", "В окне", "Fenêtré", "En ventana" } },
            { "win.fullscreen", new[] { "Fullscreen", "Schermo intero", "Полный экран", "Plein écran", "Pantalla completa" } },
            { "win.borderless", new[] { "Borderless window", "Finestra senza bordi", "Окно без рамки", "Fenêtre sans bordure", "Ventana sin bordes" } },
            { "fps.none", new[] { "No limit (about 60)", "Nessun limite (circa 60)", "Без ограничения (около 60)", "Aucune limite (environ 60)", "Sin límite (unos 60)" } },
            { "fps.30", new[] { "30 FPS (steadiest)", "30 FPS (più stabile)", "30 FPS (стабильнее всего)", "30 FPS (le plus stable)", "30 FPS (más estable)" } },
            { "vsync.off", new[] { "Off (low latency, default)", "Off (bassa latenza, predefinito)", "Выкл. (низкая задержка, по умолчанию)", "Désactivé (faible latence, par défaut)", "Desactivado (baja latencia, por defecto)" } },
            { "vsync.on", new[] { "On (waits for the display)", "On (aspetta lo schermo)", "Вкл. (ждёт дисплей)", "Activé (attend l'écran)", "Activado (espera a la pantalla)" } },
            { "vsync.tear", new[] { "Off (may tear)", "Off (può strappare)", "Выкл. (возможны разрывы)", "Désactivé (peut déchirer)", "Desactivado (puede haber tearing)" } },
            { "up.original", new[] { "Game Original (TAA)", "Originale del gioco (TAA)", "Как в игре (TAA)", "Original du jeu (TAA)", "Original del juego (TAA)" } },
            { "filter.off", new[] { "Off", "Off", "Выкл.", "Désactivé", "Desactivado" } },
            { "filter.fsr", new[] { "AMD FSR 1 + sharpening", "AMD FSR 1 + nitidezza", "AMD FSR 1 + резкость", "AMD FSR 1 + netteté", "AMD FSR 1 + nitidez" } },
            { "filter.cmaa2", new[] { "CMAA2 anti-aliasing", "Antialiasing CMAA2", "Сглаживание CMAA2", "Anticrénelage CMAA2", "Antialiasing CMAA2" } },
            { "filter.rcas", new[] { "Sharpening only", "Solo nitidezza", "Только резкость", "Netteté seule", "Solo nitidez" } },

            // Controls
            { "c.mouse", new[] { "Mouse camera speed", "Velocità telecamera col mouse", "Скорость камеры мышью", "Vitesse de la caméra à la souris", "Velocidad de cámara con el ratón" } },
            { "c.mouse.d", new[] { "The middle mouse button (or F7) captures the mouse as the camera.", "Il tasto centrale del mouse (o F7) usa il mouse come telecamera.", "Средняя кнопка мыши (или F7) захватывает мышь для камеры.", "Le bouton du milieu (ou F7) capture la souris comme caméra.", "El botón central del ratón (o F7) captura el ratón como cámara." } },
            { "c.mouseTouch", new[] { "Touchpad swipe with the mouse (free cursor + left-button drag)", "Swipe del touchpad col mouse (cursore libero + trascina col tasto sinistro)", "Свайп тачпада мышью (свободный курсор + перетаскивание левой кнопкой)", "Glisser sur le pavé tactile à la souris (curseur libre + glisser clic gauche)", "Deslizar el panel táctil con el ratón (cursor libre + arrastrar con clic izquierdo)" } },
            { "c.mouseTilt", new[] { "Mouse also tilts the controller (mouse captured)", "Il mouse inclina anche il controller (mouse catturato)", "Мышь также наклоняет геймпад (мышь захвачена)", "La souris incline aussi la manette (souris capturée)", "El ratón también inclina el mando (ratón capturado)" } },
            { "c.mouseTiltStrength", new[] { "Mouse tilt strength", "Forza inclinazione mouse", "Сила наклона мышью", "Force d'inclinaison à la souris", "Fuerza de inclinación con ratón" } },
            { "c.stick", new[] { "Xbox and other pads: Back + right stick tilts, Back + left stick swipes the touchpad", "Pad Xbox e altri: Back + levetta destra inclina, Back + levetta sinistra fa lo swipe sul touchpad", "Xbox и другие: Back + правый стик — наклон, Back + левый стик — свайп по тачпаду", "Xbox et autres : Back + stick droit incline, Back + stick gauche glisse sur le pavé tactile", "Xbox y otros: Back + stick derecho inclina, Back + stick izquierdo desliza en el panel táctil" } },
            { "c.stick.d", new[] { "For controllers without a motion sensor or a touchpad. Back + R3 (click the right stick) switches a tilt mode on and off: the right stick then tilts without holding Back. Back alone is the touchpad button. DualSense, DualShock 4 and Switch Pro use their own.", "Per i controller senza sensore di movimento o touchpad. Back + R3 (click della levetta destra) attiva e disattiva la modalità inclinazione: la levetta destra inclina senza tenere Back. Back da solo è il tasto del touchpad. DualSense, DualShock 4 e Switch Pro usano i propri.", "Для геймпадов без датчика движения или тачпада. Back + R3 (нажатие правого стика) включает и выключает режим наклона: правый стик наклоняет без удержания Back. Back сам по себе — кнопка тачпада. DualSense, DualShock 4 и Switch Pro используют свои.", "Pour les manettes sans capteur de mouvement ni pavé tactile. Back + R3 (clic du stick droit) active et désactive un mode inclinaison : le stick droit incline alors sans maintenir Back. Back seul est le bouton du pavé tactile. DualSense, DualShock 4 et Switch Pro utilisent les leurs.", "Para mandos sin sensor de movimiento ni panel táctil. Back + R3 (pulsar el stick derecho) activa y desactiva un modo de inclinación: el stick derecho inclina sin mantener Back. Back solo es el botón del panel táctil. DualSense, DualShock 4 y Switch Pro usan los suyos." } },
            { "c.tilt", new[] { "Tilt angle (degrees)", "Angolo di inclinazione (gradi)", "Угол наклона (градусы)", "Angle d'inclinaison (degrés)", "Ángulo de inclinación (grados)" } },
            { "c.tilt.d", new[] { "How far Back + right stick or the mouse tilts at full deflection. Lower is finer.", "Quanto inclina Back + levetta destra o il mouse a fondo corsa. Più basso è più preciso.", "Насколько наклоняет Back + правый стик или мышь при полном отклонении. Меньше — точнее.", "Inclinaison de Back + stick droit ou de la souris à fond. Plus bas, plus précis.", "Cuánto inclina Back + stick derecho o el ratón al máximo. Más bajo es más preciso." } },
            { "c.mic", new[] { "Microphone", "Microfono", "Микрофон", "Microphone", "Micrófono" } },
            { "c.mic.default", new[] { "Windows default", "Predefinito di Windows", "По умолчанию Windows", "Par défaut de Windows", "Predeterminado de Windows" } },
            { "c.mic.d", new[] { "The game asks you to blow into it in a few places. A DualSense on USB is a microphone too.", "In alcuni punti il gioco ti chiede di soffiare. Anche una DualSense via USB è un microfono.", "В некоторых местах игра просит подуть в микрофон. DualSense по USB — тоже микрофон.", "Le jeu vous demande de souffler à quelques endroits. Une DualSense en USB est aussi un microphone.", "En algunos puntos el juego te pide soplar. Una DualSense por USB también es un micrófono." } },
            { "c.touchKey", new[] { "Touchpad key (mouse captured)", "Tasto touchpad (mouse catturato)", "Клавиша тачпада (мышь захвачена)", "Touche du pavé tactile (souris capturée)", "Tecla del panel táctil (ratón capturado)" } },
            { "c.touchKey.d", new[] { "Hold it and move the mouse to swipe the touchpad.", "Tienilo premuto e muovi il mouse per fare lo swipe sul touchpad.", "Удерживайте её и двигайте мышь для свайпа по тачпаду.", "Maintenez-la et bougez la souris pour glisser sur le pavé tactile.", "Mantenla pulsada y mueve el ratón para deslizar en el panel táctil." } },
            { "c.triggers", new[] { "Adaptive trigger strength", "Forza dei grilletti adattivi", "Сила адаптивных курков", "Force des gâchettes adaptatives", "Fuerza de los gatillos adaptativos" } },
            { "c.triggers.d", new[] { "DualSense resistance and trigger vibration, like the PS5's Trigger Effect Intensity: 0 off, 33 weak, 66 medium (PS5 default), 100 strong. Also scales Xbox trigger rumble.", "Resistenza e vibrazione dei grilletti DualSense, come l'Intensità effetto grilletti della PS5: 0 spento, 33 debole, 66 medio (default PS5), 100 forte. Vale anche per la vibrazione dei grilletti Xbox.", "Сопротивление и вибрация курков DualSense, как «Интенсивность эффекта курков» на PS5: 0 выкл., 33 слабо, 66 средне (по умолчанию на PS5), 100 сильно. Также для вибрации курков Xbox.", "Résistance et vibration des gâchettes DualSense, comme l'intensité des effets de gâchette de la PS5 : 0 désactivé, 33 faible, 66 moyen (par défaut sur PS5), 100 fort. S'applique aussi aux gâchettes Xbox.", "Resistencia y vibración de los gatillos DualSense, como la intensidad del efecto de gatillo de PS5: 0 apagado, 33 débil, 66 medio (por defecto en PS5), 100 fuerte. También escala la vibración de gatillos de Xbox." } },
            { "c.vibration", new[] { "Vibration", "Vibrazione", "Вибрация", "Vibration", "Vibración" } },
            { "c.vibration.d", new[] { "Vibration and haptics on every controller (100 = as the game asks, 0 = off).", "Vibrazione e aptica su tutti i controller (100 = come chiede il gioco, 0 = spenta).", "Вибрация и тактильная отдача на всех геймпадах (100 — как задумано, 0 — выкл.).", "Vibration et retour haptique sur toutes les manettes (100 = comme le jeu le demande, 0 = désactivé).", "Vibración y háptica en todos los mandos (100 = como pide el juego, 0 = apagado)." } },
            { "c.padHaptics", new[] { "Xbox pad haptics", "Aptica pad Xbox", "Тактильная отдача Xbox", "Haptique manette Xbox", "Háptica de mando Xbox" } },
            { "c.padHaptics.d", new[] { "Xbox and other pads: how strongly the DualSense's fine haptics reach the motors (off by default; when on, faint ones are left out). The game's own rumble is not affected.", "Pad Xbox e altri: quanto arrivano ai motori le vibrazioni fini della DualSense (spenta di default; se la accendi, quelle deboli non passano). Il rumble del gioco non cambia.", "Xbox и другие: насколько сильно тонкая отдача DualSense передаётся на моторы (по умолчанию выкл.; если включить, слабая отдача отбрасывается). Обычная вибрация игры не меняется.", "Manettes Xbox et autres : force des vibrations fines de la DualSense sur les moteurs (désactivé par défaut ; activé, les plus faibles sont ignorées). Les vibrations du jeu ne changent pas.", "Mandos Xbox y otros: cuánto llegan a los motores las vibraciones finas de la DualSense (apagado por defecto; si lo activas, las débiles se ignoran). La vibración propia del juego no cambia." } },
            { "c.autoAssign", new[] { "The controller last connected or used is player 1", "Il controller collegato o usato per ultimo è il giocatore 1", "Последний подключённый или использованный геймпад — игрок 1", "La dernière manette connectée ou utilisée est le joueur 1", "El último mando conectado o usado es el jugador 1" } },
            { "c.autoAssign.d", new[] { "Press a button on any connected controller to play with it.", "Premi un tasto su un controller collegato per giocare con quello.", "Нажмите кнопку на любом подключённом геймпаде, чтобы играть им.", "Appuyez sur un bouton d'une manette connectée pour jouer avec.", "Pulsa un botón en cualquier mando conectado para jugar con él." } },
            { "key.off", new[] { "Off", "Spento", "Выкл.", "Désactivé", "Desactivado" } },
            { "key.x1", new[] { "Mouse side button (back)", "Tasto laterale mouse (indietro)", "Боковая кнопка мыши (назад)", "Bouton latéral de la souris (arrière)", "Botón lateral del ratón (atrás)" } },
            { "key.x2", new[] { "Mouse side button (forward)", "Tasto laterale mouse (avanti)", "Боковая кнопка мыши (вперёд)", "Bouton latéral de la souris (avant)", "Botón lateral del ratón (adelante)" } },
            { "pct.off", new[] { "Off", "Spento", "Выкл.", "Désactivé", "Apagado" } },
            { "pct.weak", new[] { "{0}% (weak)", "{0}% (debole)", "{0}% (слабо)", "{0}% (faible)", "{0}% (débil)" } },
            { "pct.ps5", new[] { "{0}% (PS5 default)", "{0}% (default PS5)", "{0}% (как на PS5)", "{0}% (défaut PS5)", "{0}% (como PS5)" } },
            { "pct.strong", new[] { "{0}% (strong)", "{0}% (forte)", "{0}% (сильно)", "{0}% (fort)", "{0}% (fuerte)" } },

            // Advanced
            { "a.gameLanguage", new[] { "Game language", "Lingua del gioco", "Язык игры", "Langue du jeu", "Idioma del juego" } },
            { "a.followWindows", new[] { "Follow Windows", "Come Windows", "Как в Windows", "Comme Windows", "Como Windows" } },
            { "a.overlay", new[] { "Performance overlay", "Overlay prestazioni", "Оверлей производительности", "Affichage des performances", "Superposición de rendimiento" } },
            { "a.overlay.off", new[] { "Off (F10 shows it)", "Off (F10 lo mostra)", "Выкл. (F10 показывает)", "Désactivé (F10 l'affiche)", "Desactivado (F10 lo muestra)" } },
            { "a.overlay.fps", new[] { "FPS page", "Pagina FPS", "Страница FPS", "Page FPS", "Página FPS" } },
            { "a.overlay.full", new[] { "Detailed page", "Pagina dettagliata", "Подробная страница", "Page détaillée", "Página detallada" } },
            { "a.shaders", new[] { "Shader compiling", "Compilazione shader", "Компиляция шейдеров", "Compilation des shaders", "Compilación de shaders" } },
            { "a.shaders.d", new[] { "What the game does while a new graphics pipeline compiles. Quit from the game's menu to keep the compiled ones.", "Cosa fa il gioco mentre compila una nuova pipeline grafica. Esci dal menu del gioco per conservare quelle compilate.", "Что делает игра, пока компилируется новый графический конвейер. Выходите через меню игры, чтобы сохранить готовые.", "Ce que fait le jeu pendant la compilation d'un nouveau pipeline graphique. Quittez depuis le menu du jeu pour garder ceux déjà compilés.", "Lo que hace el juego mientras compila un nuevo pipeline gráfico. Sal desde el menú del juego para conservar los compilados." } },
            { "a.shaders.default", new[] { "Default", "Predefinito", "По умолчанию", "Par défaut", "Predeterminado" } },
            { "a.shaders.fewer", new[] { "Fewer stutters on a first run", "Meno scatti al primo avvio", "Меньше рывков при первом запуске", "Moins de saccades au premier lancement", "Menos tirones en la primera partida" } },
            { "a.shaders.wait", new[] { "Always wait (no missing objects)", "Aspetta sempre (nessun oggetto mancante)", "Всегда ждать (без пропавших объектов)", "Toujours attendre (aucun objet manquant)", "Esperar siempre (sin objetos ausentes)" } },
            { "a.gpu", new[] { "GPU (part of its name)", "GPU (parte del nome)", "GPU (часть названия)", "GPU (partie du nom)", "GPU (parte del nombre)" } },
            { "a.gpu.d", new[] { "Empty: automatic. For example geforce or radeon.", "Vuoto: automatico. Per esempio geforce o radeon.", "Пусто — автоматически. Например, geforce или radeon.", "Vide : automatique. Par exemple geforce ou radeon.", "Vacío: automático. Por ejemplo geforce o radeon." } },
            { "a.record", new[] { "Record performance (for bug reports)", "Registra le prestazioni (per le segnalazioni)", "Записывать производительность (для отчётов)", "Enregistrer les performances (pour les rapports)", "Grabar el rendimiento (para los informes)" } },
            { "a.record.d", new[] {
                "Records every frame and the memory use while you play. When the game closes, report.txt opens: attach it with frames.txt to your GitHub issue. It holds no personal data or folder paths.",
                "Registra ogni fotogramma e l'uso della memoria mentre giochi. Quando chiudi il gioco si apre report.txt: allegalo con frames.txt alla tua segnalazione su GitHub. Non contiene dati personali né percorsi delle cartelle.",
                "Записывает каждый кадр и использование памяти во время игры. После закрытия игры откроется report.txt: приложите его вместе с frames.txt к вашему отчёту на GitHub. В нём нет личных данных и путей к папкам.",
                "Enregistre chaque image et l'utilisation de la mémoire pendant que vous jouez. À la fermeture du jeu, report.txt s'ouvre : joignez-le avec frames.txt à votre rapport GitHub. Il ne contient ni données personnelles ni chemins de dossiers.",
                "Graba cada fotograma y el uso de memoria mientras juegas. Al cerrar el juego se abre report.txt: adjúntalo con frames.txt a tu informe en GitHub. No contiene datos personales ni rutas de carpetas." } },
            { "rec.saved", new[] {
                "Performance recording saved. Attach report.txt and frames.txt (selected folder) to your GitHub issue.",
                "Registrazione delle prestazioni salvata. Allega report.txt e frames.txt (cartella selezionata) alla tua segnalazione su GitHub.",
                "Запись производительности сохранена. Приложите report.txt и frames.txt (выбранная папка) к отчёту на GitHub.",
                "Enregistrement des performances sauvegardé. Joignez report.txt et frames.txt (dossier sélectionné) à votre rapport GitHub.",
                "Grabación del rendimiento guardada. Adjunta report.txt y frames.txt (carpeta seleccionada) a tu informe en GitHub." } },
            { "play.reconvert", new[] {
                "This PlayroomNative version has a new engine: the game is converted again from your dump first (a few minutes, only this once). Your saves and trophies stay.",
                "Questa versione di PlayroomNative ha un motore nuovo: prima il gioco viene convertito di nuovo dal tuo dump (qualche minuto, solo questa volta). Salvataggi e trofei restano.",
                "В этой версии PlayroomNative новый движок: сначала игра будет заново преобразована из вашего дампа (несколько минут, только один раз). Сохранения и трофеи останутся.",
                "Cette version de PlayroomNative a un nouveau moteur : le jeu est d'abord reconverti depuis votre dump (quelques minutes, une seule fois). Vos sauvegardes et trophées sont conservés.",
                "Esta versión de PlayroomNative tiene un motor nuevo: primero el juego se convierte de nuevo desde tu dump (unos minutos, solo esta vez). Tus partidas y trofeos se conservan." } },
            { "dlss.devdll", new[] {
                "Your nvngx_dlss.dll is NVIDIA's development DLL: it always draws \"DLSS SDK - DO NOT DISTRIBUTE\" in a corner of the game. Download NVIDIA's release DLL from NVIDIA's GitHub now (about 57 MB) and use it instead? The development one is kept beside it.",
                "Il tuo nvngx_dlss.dll è la DLL di sviluppo di NVIDIA: disegna sempre \"DLSS SDK - DO NOT DISTRIBUTE\" in un angolo del gioco. Scarico ora la DLL definitiva dal GitHub di NVIDIA (circa 57 MB) e la uso al suo posto? Quella di sviluppo resta accanto.",
                "Ваш nvngx_dlss.dll — отладочная DLL NVIDIA: она всегда рисует «DLSS SDK - DO NOT DISTRIBUTE» в углу игры. Скачать сейчас релизную DLL с GitHub NVIDIA (около 57 МБ) и использовать её? Отладочная останется рядом.",
                "Votre nvngx_dlss.dll est la DLL de développement de NVIDIA : elle affiche toujours « DLSS SDK - DO NOT DISTRIBUTE » dans un coin du jeu. Télécharger maintenant la DLL finale depuis le GitHub de NVIDIA (environ 57 Mo) et l'utiliser à la place ? Celle de développement est conservée à côté.",
                "Tu nvngx_dlss.dll es la DLL de desarrollo de NVIDIA: siempre dibuja «DLSS SDK - DO NOT DISTRIBUTE» en una esquina del juego. ¿Descargar ahora la DLL final desde el GitHub de NVIDIA (unos 57 MB) y usarla en su lugar? La de desarrollo se conserva al lado." } },
            { "dlss.fixed", new[] { "Done: NVIDIA's release DLSS DLL is in place, the text is gone.", "Fatto: ora c'è la DLL DLSS definitiva di NVIDIA, la scritta non c'è più.", "Готово: установлена релизная DLL DLSS от NVIDIA, надписи больше нет.", "C'est fait : la DLL DLSS finale de NVIDIA est en place, le texte a disparu.", "Hecho: ya está la DLL DLSS final de NVIDIA, el texto ha desaparecido." } },
            { "dlss.fixfailed", new[] { "The release DLSS DLL could not be installed ({0}). The game starts with the current one.", "Non è stato possibile installare la DLL DLSS definitiva ({0}). Il gioco parte con quella attuale.", "Не удалось установить релизную DLL DLSS ({0}). Игра запустится с текущей.", "La DLL DLSS finale n'a pas pu être installée ({0}). Le jeu démarre avec l'actuelle.", "No se pudo instalar la DLL DLSS final ({0}). El juego se inicia con la actual." } },
            { "a.memory", new[] { "Memory", "Memoria", "Память", "Mémoire", "Memoria" } },
            { "a.memory.d", new[] {
                "Performance loads the game's memory up front (fewer hitches, more RAM). Saving loads it when it is first used (up to ~6 GB less RAM, a few more small hitches the first time). Automatic saves on PCs with 16 GB or less.",
                "Prestazioni carica in anticipo la memoria del gioco (meno scatti, più RAM). Risparmio la carica quando serve la prima volta (fino a ~6 GB di RAM in meno, qualche piccolo scatto in più la prima volta). Automatico risparmia sui PC con 16 GB o meno.",
                "«Производительность» загружает память игры заранее (меньше подтормаживаний, больше ОЗУ). «Экономия» загружает её при первом использовании (до ~6 ГБ ОЗУ меньше, немного больше мелких рывков в первый раз). «Авто» экономит на ПК с 16 ГБ или меньше.",
                "Performances charge la mémoire du jeu à l'avance (moins d'à-coups, plus de RAM). Économie la charge à la première utilisation (jusqu'à ~6 Go de RAM en moins, quelques petits à-coups de plus la première fois). Automatique économise sur les PC de 16 Go ou moins.",
                "Rendimiento carga la memoria del juego por adelantado (menos tirones, más RAM). Ahorro la carga cuando se usa por primera vez (hasta ~6 GB menos de RAM, algunos tirones más la primera vez). Automático ahorra en PC con 16 GB o menos." } },
            { "a.memory.auto", new[] { "Automatic", "Automatico", "Авто", "Automatique", "Automático" } },
            { "a.memory.performance", new[] { "Performance", "Prestazioni", "Производительность", "Performances", "Rendimiento" } },
            { "a.memory.saving", new[] { "Saving (16 GB PCs)", "Risparmio (PC da 16 GB)", "Экономия (ПК с 16 ГБ)", "Économie (PC de 16 Go)", "Ahorro (PC de 16 GB)" } },
            { "a.notice", new[] { "Show the \"Compiling shaders\" notice in game", "Mostra l'avviso \"Compiling shaders\" in gioco", "Показывать в игре уведомление «Compiling shaders»", "Afficher l'avis « Compiling shaders » en jeu", "Mostrar el aviso «Compiling shaders» en el juego" } },
            { "a.rt", new[] { "Hardware ray tracing (when the card has it)", "Ray tracing hardware (se la scheda lo ha)", "Аппаратная трассировка лучей (если есть у карты)", "Ray tracing matériel (si la carte l'a)", "Trazado de rayos por hardware (si la tarjeta lo tiene)" } },
            { "a.rt.d", new[] { "Off computes the game's ray tracing in shaders on any card. Try it off if reflections look wrong or the game is unstable.", "Spento: il ray tracing del gioco viene calcolato negli shader, su qualsiasi scheda. Prova a spegnerlo se i riflessi sono strani o il gioco è instabile.", "Выкл.: трассировка считается в шейдерах на любой карте. Попробуйте выключить, если отражения неправильные или игра нестабильна.", "Désactivé : le ray tracing est calculé dans les shaders, sur toute carte. Essayez-le si les reflets semblent faux ou si le jeu est instable.", "Apagado: el trazado de rayos se calcula en shaders en cualquier tarjeta. Pruébalo si los reflejos se ven mal o el juego es inestable." } },
            { "a.rt.gtx", new[] { "Hardware ray tracing (off: a GTX card has no RT cores)", "Ray tracing hardware (spento: una GTX non ha RT core)", "Аппаратная трассировка (выкл.: у GTX нет RT-ядер)", "Ray tracing matériel (désactivé : une GTX n'a pas de cœurs RT)", "Trazado de rayos por hardware (apagado: una GTX no tiene núcleos RT)" } },

            // Tips on the Play page: controls, features and facts about the game, one after the other
            { "tips.title", new[] { "Tips and curiosities", "Consigli e curiosità", "Советы и интересные факты", "Astuces et anecdotes", "Consejos y curiosidades" } },
            { "tip.01", new[] {
                "Xbox controller: hold Back (View) and push the right stick to tilt. Back + R3 keeps tilt on, so the right stick alone steers.",
                "Pad Xbox: tieni Back (View) e spingi la levetta destra per inclinare. Back + R3 tiene l'inclinazione attiva: guidi con la sola levetta destra.",
                "Геймпад Xbox: удерживайте Back (View) и двигайте правый стик для наклона. Back + R3 оставляет наклон включённым: управляйте одним правым стиком.",
                "Manette Xbox : maintenez Back (View) et poussez le stick droit pour incliner. Back + R3 garde l'inclinaison active : le stick droit seul suffit.",
                "Mando de Xbox: mantén Back (View) y empuja el stick derecho para inclinar. Back + R3 deja la inclinación activa: basta el stick derecho." } },
            { "tip.02", new[] {
                "Xbox controller: hold Back and flick the left stick to swipe the touchpad. Back on its own presses the touchpad.",
                "Pad Xbox: tieni Back e dai un colpetto alla levetta sinistra per lo swipe sul touchpad. Back da solo preme il touchpad.",
                "Геймпад Xbox: удерживайте Back и резко двиньте левый стик для свайпа по тачпаду. Back сам по себе нажимает тачпад.",
                "Manette Xbox : maintenez Back et donnez un coup de stick gauche pour glisser sur le pavé tactile. Back seul appuie dessus.",
                "Mando de Xbox: mantén Back y mueve rápido el stick izquierdo para deslizar en el panel táctil. Back solo lo pulsa." } },
            { "tip.03", new[] {
                "Keyboard and mouse: the middle mouse button (or F7) makes the mouse the camera; hold Left Alt and move the mouse to swipe the touchpad.",
                "Tastiera e mouse: il tasto centrale (o F7) trasforma il mouse nella telecamera; tieni Alt sinistro e muovi il mouse per lo swipe sul touchpad.",
                "Клавиатура и мышь: средняя кнопка (или F7) делает мышь камерой; удерживайте левый Alt и двигайте мышь для свайпа по тачпаду.",
                "Clavier et souris : le bouton du milieu (ou F7) fait de la souris la caméra ; maintenez Alt gauche et bougez la souris pour glisser sur le pavé tactile.",
                "Teclado y ratón: el botón central (o F7) convierte el ratón en la cámara; mantén Alt izquierdo y mueve el ratón para deslizar en el panel táctil." } },
            { "tip.04", new[] {
                "F11 switches the game between a window and full screen; F10 shows the performance overlay.",
                "F11 passa il gioco da finestra a schermo intero; F10 mostra l'overlay delle prestazioni.",
                "F11 переключает игру между окном и полным экраном; F10 показывает оверлей производительности.",
                "F11 fait passer le jeu de la fenêtre au plein écran ; F10 affiche les performances.",
                "F11 cambia el juego entre ventana y pantalla completa; F10 muestra la superposición de rendimiento." } },
            { "tip.05", new[] {
                "Quit from the game's own menu: the shaders compiled while you played are saved, and the next start stutters less.",
                "Esci dal menu del gioco: gli shader compilati mentre giocavi vengono salvati e al prossimo avvio ci sono meno scatti.",
                "Выходите через меню игры: шейдеры, скомпилированные за сессию, сохранятся, и при следующем запуске рывков будет меньше.",
                "Quittez depuis le menu du jeu : les shaders compilés pendant la partie sont gardés et le prochain lancement saccade moins.",
                "Sal desde el menú del juego: los shaders compilados mientras jugabas se guardan y el próximo inicio da menos tirones." } },
            { "tip.06", new[] {
                "The Trophies page lists all 51 trophies with your progress. Counters such as puzzle pieces and gacha prizes include what you found before.",
                "La pagina Trofei elenca tutti i 51 trofei con i tuoi progressi. I contatori, come pezzi di puzzle e premi gacha, includono quello che hai già trovato.",
                "На странице «Трофеи» все 51 трофей и ваш прогресс. Счётчики, например кусочки пазла и призы гачи, учитывают уже найденное.",
                "La page Trophées liste les 51 trophées avec votre progression. Les compteurs, comme les pièces de puzzle et les lots du gacha, incluent ce que vous avez déjà trouvé.",
                "La página Trofeos muestra los 51 trofeos con tu progreso. Los contadores, como piezas de puzle y premios gacha, incluyen lo que ya encontraste." } },
            { "tip.07", new[] {
                "Triggers too stiff? Controls → Adaptive trigger strength: 66 is the PS5's default, 0 turns the effects off.",
                "Grilletti troppo duri? Controlli → Forza dei grilletti adattivi: 66 è il default della PS5, 0 spegne gli effetti.",
                "Курки слишком тугие? «Управление» → «Сила адаптивных курков»: 66 — как на PS5 по умолчанию, 0 выключает эффекты.",
                "Gâchettes trop dures ? Commandes → Force des gâchettes adaptatives : 66 est le réglage par défaut de la PS5, 0 coupe les effets.",
                "¿Gatillos demasiado duros? Controles → Fuerza de los gatillos adaptativos: 66 es el valor por defecto de PS5, 0 apaga los efectos." } },
            { "tip.08", new[] {
                "A DualSense plays the game's controller sounds from its own speaker, over USB or Bluetooth, and can be connected while you play.",
                "La DualSense riproduce dal suo altoparlante i suoni del controller, via USB o Bluetooth, e puoi collegarla mentre giochi.",
                "DualSense воспроизводит звуки геймпада через свой динамик по USB или Bluetooth, и его можно подключить прямо во время игры.",
                "La DualSense joue les sons de la manette par son haut-parleur, en USB ou en Bluetooth, et peut être branchée en pleine partie.",
                "La DualSense reproduce los sonidos del mando por su altavoz, por USB o Bluetooth, y puedes conectarla mientras juegas." } },
            { "tip.09", new[] {
                "In the PlayStation Labo, spend your coins at the gacha machine: L2 pulls the lever, then keep hitting R2 until the capsule cracks open.",
                "Nel PlayStation Labo spendi le monete alla macchina gacha: L2 tira la leva, poi colpisci con R2 finché la capsula si apre.",
                "В PlayStation Labo тратьте монеты в автомате гача: L2 тянет рычаг, затем бейте R2, пока капсула не откроется.",
                "Dans le PlayStation Labo, dépensez vos pièces au gacha : L2 tire le levier, puis frappez avec R2 jusqu'à ce que la capsule s'ouvre.",
                "En el PlayStation Labo, gasta tus monedas en la máquina gacha: L2 tira de la palanca y luego golpea con R2 hasta que la cápsula se abra." } },
            { "tip.10", new[] {
                "With a DualSense in hand, flick the controller while the gacha machine holds a prize to toss it up and catch it.",
                "Con la DualSense, dai uno scatto al controller mentre la macchina gacha tiene un premio: lo lancia in aria e lo riprende.",
                "С DualSense резко дёрните геймпад, пока автомат гача держит приз, — он подбросит его и поймает.",
                "Avec une DualSense, donnez un coup sec à la manette quand le gacha tient un lot : il le lance en l'air et le rattrape.",
                "Con una DualSense, sacude el mando mientras la máquina gacha sostiene un premio: lo lanza al aire y lo atrapa." } },
            { "tip.11", new[] {
                "Did you know? The four worlds are named after parts of the PS5: Cooling Springs, GPU Jungle, SSD Speedway and Memory Meadow.",
                "Lo sapevi? I quattro mondi prendono il nome da parti della PS5: Fonti Raffreddanti, Giungla della GPU, Circuito SSD e Giardini Memoria.",
                "Знаете ли вы? Четыре мира названы в честь частей PS5: система охлаждения, графический процессор, SSD и память.",
                "Le saviez-vous ? Les quatre mondes portent le nom de pièces de la PS5 : refroidissement, GPU, SSD et mémoire.",
                "¿Sabías que...? Los cuatro mundos llevan el nombre de piezas de la PS5: refrigeración, GPU, SSD y memoria." } },
            { "tip.12", new[] {
                "Did you know? Astro's Playroom came installed on every PS5 at launch in November 2020, to show off the DualSense. Team ASOBI in Tokyo made it.",
                "Lo sapevi? Astro's Playroom era preinstallato su ogni PS5 al lancio, a novembre 2020, per mostrare la DualSense. L'ha creato il Team ASOBI di Tokyo.",
                "Знаете ли вы? Astro's Playroom был предустановлен на каждой PS5 на старте продаж в ноябре 2020 года, чтобы показать DualSense. Его сделала токийская Team ASOBI.",
                "Le saviez-vous ? Astro's Playroom était installé sur chaque PS5 à sa sortie en novembre 2020, pour montrer la DualSense. Il a été créé par la Team ASOBI à Tokyo.",
                "¿Sabías que...? Astro's Playroom venía instalado en todas las PS5 en su lanzamiento, en noviembre de 2020, para mostrar la DualSense. Lo creó Team ASOBI en Tokio." } },
            { "tip.13", new[] {
                "Did you know? The artifacts you find are models of real PlayStation consoles and accessories, from the first PlayStation to the PS5. They end up on show in the PlayStation Labo.",
                "Lo sapevi? I manufatti che trovi sono modellini di console e accessori PlayStation veri, dalla prima PlayStation alla PS5, esposti poi nel PlayStation Labo.",
                "Знаете ли вы? Артефакты — это модели настоящих консолей и аксессуаров PlayStation, от первой PlayStation до PS5. Они выставлены в PlayStation Labo.",
                "Le saviez-vous ? Les artefacts sont des maquettes de vraies consoles et accessoires PlayStation, de la première PlayStation à la PS5, exposées dans le PlayStation Labo.",
                "¿Sabías que...? Los artefactos son maquetas de consolas y accesorios PlayStation reales, desde la primera PlayStation hasta la PS5, expuestos en el PlayStation Labo." } },
            { "tip.14", new[] {
                "Did you know? Many of the bots you meet are dressed as characters from PlayStation games. Look closely and you will recognise a few.",
                "Lo sapevi? Molti dei bot che incontri sono travestiti da personaggi dei giochi PlayStation. Guarda bene e ne riconoscerai qualcuno.",
                "Знаете ли вы? Многие боты одеты как персонажи игр PlayStation. Присмотритесь — кого-то вы точно узнаете.",
                "Le saviez-vous ? Beaucoup de bots sont déguisés en personnages de jeux PlayStation. Regardez bien, vous en reconnaîtrez quelques-uns.",
                "¿Sabías que...? Muchos de los bots que encuentras van disfrazados de personajes de juegos de PlayStation. Fíjate bien y reconocerás a algunos." } },
            { "tip.15", new[] {
                "Did you know? The puzzle pieces you collect fill in large murals in the PlayStation Labo.",
                "Lo sapevi? I pezzi di puzzle che raccogli completano grandi murales nel PlayStation Labo.",
                "Знаете ли вы? Собранные кусочки пазла складываются в большие картины на стенах PlayStation Labo.",
                "Le saviez-vous ? Les pièces de puzzle que vous ramassez complètent de grandes fresques dans le PlayStation Labo.",
                "¿Sabías que...? Las piezas de puzle que recoges completan grandes murales en el PlayStation Labo." } },

            // Trophies
            { "nav.trophies", new[] { "Trophies", "Trofei", "Трофеи", "Trophées", "Trofeos" } },
            { "t.summary", new[] { "{0} of {1} unlocked ({2}%)", "{0} su {1} sbloccati ({2}%)", "Получено {0} из {1} ({2}%)", "{0} sur {1} débloqués ({2} %)", "{0} de {1} desbloqueados ({2}%)" } },
            { "t.note", new[] {
                "Trophies unlock while you play, as on a PS5, and are kept in Output\\anykyty\\_trophy. Those that count something (puzzle pieces, artifacts, gacha prizes) include what you collected before: they unlock with the next one you find. Level trophies unlock when you clear the level.",
                "I trofei si sbloccano mentre giochi, come su PS5, e sono salvati in Output\\anykyty\\_trophy. Quelli che contano qualcosa (pezzi di puzzle, manufatti, premi gacha) includono quello che hai già raccolto: si sbloccano col prossimo che trovi. I trofei dei livelli si sbloccano completando il livello.",
                "Трофеи открываются во время игры, как на PS5, и хранятся в Output\\anykyty\\_trophy. Те, что что-то считают (кусочки пазла, артефакты, призы гачи), учитывают уже собранное: они откроются со следующей находкой. Трофеи уровней открываются при прохождении уровня.",
                "Les trophées se débloquent pendant le jeu, comme sur PS5, et sont gardés dans Output\\anykyty\\_trophy. Ceux qui comptent quelque chose (pièces de puzzle, artefacts, lots du gacha) incluent ce que vous avez déjà ramassé : ils se débloquent avec le prochain trouvé. Les trophées de niveau se débloquent en terminant le niveau.",
                "Los trofeos se desbloquean mientras juegas, como en PS5, y se guardan en Output\\anykyty\\_trophy. Los que cuentan algo (piezas de puzle, artefactos, premios gacha) incluyen lo que ya recogiste: se desbloquean con el siguiente que encuentres. Los trofeos de nivel se desbloquean al completar el nivel." } },
            { "t.none", new[] { "The trophy list appears once the game is converted (it is read from your game).", "L'elenco dei trofei appare dopo la conversione (viene letto dal tuo gioco).", "Список трофеев появится после конвертации (он читается из вашей игры).", "La liste des trophées apparaît une fois le jeu converti (elle est lue depuis votre jeu).", "La lista de trofeos aparece tras convertir el juego (se lee de tu juego)." } },
            { "t.unlocked", new[] { "Unlocked {0}", "Sbloccato il {0}", "Получен {0}", "Débloqué le {0}", "Desbloqueado el {0}" } },
            { "t.locked", new[] { "Locked", "Da sbloccare", "Не получен", "Verrouillé", "Bloqueado" } },
            { "t.hidden", new[] { "Hidden trophy", "Trofeo nascosto", "Скрытый трофей", "Trophée caché", "Trofeo oculto" } },
            { "t.hiddenDetail", new[] { "Keep playing to reveal it.", "Continua a giocare per scoprirlo.", "Играйте дальше, чтобы узнать.", "Continuez à jouer pour le découvrir.", "Sigue jugando para descubrirlo." } },
            { "toast.title", new[] { "Trophy unlocked", "Trofeo sbloccato", "Трофей получен", "Trophée débloqué", "Trofeo desbloqueado" } },
            { "t.notice", new[] { "Show unlocked trophies over the game (top right corner, 6 seconds)", "Mostra i trofei sbloccati sopra il gioco (in alto a destra, 6 secondi)", "Показывать полученные трофеи поверх игры (справа вверху, 6 секунд)", "Afficher les trophées débloqués par-dessus le jeu (en haut à droite, 6 secondes)", "Mostrar los trofeos desbloqueados sobre el juego (arriba a la derecha, 6 segundos)" } },
            { "t.P", new[] { "Platinum", "Platino", "Платина", "Platine", "Platino" } },
            { "t.G", new[] { "Gold", "Oro", "Золото", "Or", "Oro" } },
            { "t.S", new[] { "Silver", "Argento", "Серебро", "Argent", "Plata" } },
            { "t.B", new[] { "Bronze", "Bronzo", "Бронза", "Bronze", "Bronce" } },
            { "home.trophies", new[] { "Trophies: {0} of {1}", "Trofei: {0} su {1}", "Трофеи: {0} из {1}", "Trophées : {0} sur {1}", "Trofeos: {0} de {1}" } },

            // Updates
            { "upd.title", new[] { "Updates", "Aggiornamenti", "Обновления", "Mises à jour", "Actualizaciones" } },
            { "upd.check", new[] { "Check for updates", "Controlla aggiornamenti", "Проверить обновления", "Rechercher des mises à jour", "Buscar actualizaciones" } },
            { "upd.checking", new[] { "Checking...", "Controllo...", "Проверка...", "Recherche...", "Comprobando..." } },
            { "upd.latest", new[] { "You have the latest version ({0}).", "Hai l'ultima versione ({0}).", "У вас последняя версия ({0}).", "Vous avez la dernière version ({0}).", "Tienes la última versión ({0})." } },
            { "upd.available", new[] { "Version {0} is available.", "È disponibile la versione {0}.", "Доступна версия {0}.", "La version {0} est disponible.", "La versión {0} está disponible." } },
            { "upd.install", new[] { "Download and install {0}", "Scarica e installa {0}", "Скачать и установить {0}", "Télécharger et installer {0}", "Descargar e instalar {0}" } },
            { "upd.button", new[] { "⬇  Update to {0}", "⬇  Aggiorna a {0}", "⬇  Обновить до {0}", "⬇  Mettre à jour en {0}", "⬇  Actualizar a {0}" } },
            { "upd.confirm", new[] {
                "Download PlayroomNative {0} ({1} MB) and install it? The launcher closes and opens again; your saves, trophies and settings are kept.",
                "Scaricare e installare PlayroomNative {0} ({1} MB)? Il launcher si chiude e si riapre; salvataggi, trofei e impostazioni restano.",
                "Скачать и установить PlayroomNative {0} ({1} МБ)? Лаунчер закроется и откроется снова; сохранения, трофеи и настройки останутся.",
                "Télécharger et installer PlayroomNative {0} ({1} Mo) ? Le lanceur se ferme puis se rouvre ; sauvegardes, trophées et réglages sont conservés.",
                "¿Descargar e instalar PlayroomNative {0} ({1} MB)? El lanzador se cierra y se vuelve a abrir; tus partidas, trofeos y ajustes se conservan." } },
            { "upd.downloading", new[] { "Downloading... {0}%", "Download in corso... {0}%", "Загрузка... {0}%", "Téléchargement... {0} %", "Descargando... {0}%" } },
            { "upd.failed", new[] { "The update did not work: {0}", "L'aggiornamento non è riuscito: {0}", "Обновление не удалось: {0}", "La mise à jour a échoué : {0}", "La actualización falló: {0}" } },
            { "upd.source", new[] { "This is a source build: update it with git.", "Questa è una build dai sorgenti: aggiornala con git.", "Это сборка из исходников: обновляйте её через git.", "Ceci est une version compilée depuis les sources : mettez-la à jour avec git.", "Esta es una compilación desde el código: actualízala con git." } },
            { "upd.recomp", new[] { "RecompLauncher keeps this game up to date.", "RecompLauncher tiene aggiornato questo gioco.", "RecompLauncher обновляет эту игру сам.", "RecompLauncher tient ce jeu à jour.", "RecompLauncher mantiene este juego actualizado." } },
            { "upd.done", new[] { "PlayroomNative was updated to {0}. The game is refreshed now (under a minute).", "PlayroomNative è stato aggiornato a {0}. Ora il gioco viene aggiornato (meno di un minuto).", "PlayroomNative обновлён до {0}. Сейчас игра обновится (меньше минуты).", "PlayroomNative a été mis à jour en {0}. Le jeu est maintenant actualisé (moins d'une minute).", "PlayroomNative se actualizó a {0}. Ahora se actualiza el juego (menos de un minuto)." } },
            { "upd.running", new[] { "Close the game before updating.", "Chiudi il gioco prima di aggiornare.", "Закройте игру перед обновлением.", "Fermez le jeu avant la mise à jour.", "Cierra el juego antes de actualizar." } },
            { "upd.auto", new[] { "Look for updates when the launcher starts", "Cerca aggiornamenti all'avvio del launcher", "Искать обновления при запуске лаунчера", "Rechercher les mises à jour au démarrage du lanceur", "Buscar actualizaciones al abrir el lanzador" } },

            // About
            { "about.title", new[] { "About PlayroomNative", "Informazioni su PlayroomNative", "О PlayroomNative", "À propos de PlayroomNative", "Acerca de PlayroomNative" } },
            { "about.version", new[] { "Version {0}", "Versione {0}", "Версия {0}", "Version {0}", "Versión {0}" } },
            { "about.text", new[] {
                "An unofficial PC port of Astro's Playroom (PS5, PPSA01325, 01.905.000) built on AnyKyty. It needs your own legally obtained, decrypted dump: no game files are included. Not affiliated with Sony Interactive Entertainment or Team ASOBI.",
                "Un port PC non ufficiale di Astro's Playroom (PS5, PPSA01325, 01.905.000) basato su AnyKyty. Serve il tuo dump decriptato, ottenuto legalmente: non contiene file del gioco. Non affiliato a Sony Interactive Entertainment o Team ASOBI.",
                "Неофициальный порт Astro's Playroom (PS5, PPSA01325, 01.905.000) для ПК на основе AnyKyty. Нужен ваш собственный законно полученный расшифрованный дамп: файлов игры здесь нет. Не связан с Sony Interactive Entertainment или Team ASOBI.",
                "Un portage PC non officiel d'Astro's Playroom (PS5, PPSA01325, 01.905.000) basé sur AnyKyty. Il faut votre propre dump déchiffré, obtenu légalement : aucun fichier du jeu n'est inclus. Non affilié à Sony Interactive Entertainment ni à Team ASOBI.",
                "Un port no oficial para PC de Astro's Playroom (PS5, PPSA01325, 01.905.000) basado en AnyKyty. Necesitas tu propio dump descifrado y obtenido legalmente: no incluye archivos del juego. Sin relación con Sony Interactive Entertainment ni Team ASOBI." } },
            { "about.credits", new[] { "Thanks to", "Grazie a", "Благодарности", "Merci à", "Gracias a" } },
            { "about.creditList", new[] {
                "miomjon: NVIDIA DLSS, DualSense speaker and controller hot-plug\r\nsimnJS and boykopovar: AnyKyty and AnyPS5\r\nInoriRus and the KytyPS5 contributors: the Kyty graphics core, the trigger state fix\r\nyugendren: Kestrel's timestep patches\r\nEvery player who sent a report or a log",
                "miomjon: NVIDIA DLSS, speaker DualSense e collegamento dei controller a caldo\r\nsimnJS e boykopovar: AnyKyty e AnyPS5\r\nInoriRus e i contributori di KytyPS5: il core grafico Kyty, la correzione dello stato dei grilletti\r\nyugendren: le patch di timestep di Kestrel\r\nTutti i giocatori che hanno mandato una segnalazione o un log",
                "miomjon: NVIDIA DLSS, динамик DualSense и горячее подключение геймпадов\r\nsimnJS и boykopovar: AnyKyty и AnyPS5\r\nInoriRus и участники KytyPS5: графическое ядро Kyty, исправление состояния курков\r\nyugendren: патчи таймстепа Kestrel\r\nВсем игрокам, приславшим отчёт или журнал",
                "miomjon : NVIDIA DLSS, haut-parleur DualSense et branchement à chaud des manettes\r\nsimnJS et boykopovar : AnyKyty et AnyPS5\r\nInoriRus et les contributeurs de KytyPS5 : le cœur graphique Kyty, la correction de l'état des gâchettes\r\nyugendren : les correctifs de pas de temps de Kestrel\r\nTous les joueurs qui ont envoyé un rapport ou un journal",
                "miomjon: NVIDIA DLSS, altavoz DualSense y conexión de mandos en caliente\r\nsimnJS y boykopovar: AnyKyty y AnyPS5\r\nInoriRus y los colaboradores de KytyPS5: el núcleo gráfico Kyty, la corrección del estado de gatillos\r\nyugendren: los parches de paso de tiempo de Kestrel\r\nTodos los jugadores que enviaron un informe o un registro" } },
            { "about.links", new[] { "Project page and reports", "Pagina del progetto e segnalazioni", "Страница проекта и отчёты", "Page du projet et signalements", "Página del proyecto e informes" } },
            { "about.license", new[] { "Free software under the GNU GPL version 2. The background is your own game's art, read from your dump.", "Software libero con licenza GNU GPL versione 2. Lo sfondo è l'immagine del tuo gioco, letta dal tuo dump.", "Свободное ПО под лицензией GNU GPL версии 2. Фон — изображение из вашей игры, прочитанное из дампа.", "Logiciel libre sous GNU GPL version 2. Le fond est l'image de votre propre jeu, lue depuis votre dump.", "Software libre bajo la GNU GPL versión 2. El fondo es la imagen de tu propio juego, leída de tu dump." } },
        };
    }
}
