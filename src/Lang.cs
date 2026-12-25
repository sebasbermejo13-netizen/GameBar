// Idioma de la interfaz: español (base) o inglés. "Automático" sigue el idioma de Windows.
using System.Collections.Generic;
using System.Globalization;

namespace BarraJuegos
{
    static class L
    {
        public static bool En;

        public static void Init(string lang)
        {
            if (lang == "en") En = true;
            else if (lang == "es") En = false;
            else En = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "es";
        }

        public static CultureInfo Culture { get { return new CultureInfo(En ? "en-US" : "es-ES"); } }

        public static string T(string es)
        {
            string v;
            return En && D.TryGetValue(es, out v) ? v : es;
        }

        static readonly Dictionary<string, string> D = new Dictionary<string, string>
        {
            // menú del icono y avisos
            { "Configurar", "Settings" },
            { "Abrir carpeta de juegos", "Open games folder" },
            { "Salir", "Exit" },
            { "Activar barra de juegos", "Turn on game bar" },
            { "Desactivar barra de juegos", "Turn off game bar" },
            { "Actualizado a la versión ", "Updated to version " },
            { "Barra de tareas", "Taskbar" },
            { "GameBar · Ajustes", "GameBar · Settings" },

            // ventana principal
            { "Jugar", "Play" },
            { "Añadir", "Add" },
            { " juego", " game" },
            { " juegos", " games" },
            { "Tu biblioteca está vacía", "Your library is empty" },
            { "Añadir juegos", "Add games" },
            { "Arrastra aquí accesos directos de tus juegos o pulsa el botón.", "Drag your game shortcuts here or press the button." },
            { "Elige accesos directos o programas para tu barra.", "Pick shortcuts or programs for your bar." },
            { "Biblioteca", "Library" },
            { "Añadir juego", "Add game" },
            { "Programa", "Program" },
            { "Enlace", "Link" },
            { "Acceso directo", "Shortcut" },
            { "Escribe el nombre   ·   Enter guarda   ·   Esc cancela", "Type the name   ·   Enter saves   ·   Esc cancels" },
            { " de ", " of " },
            { "Imagen personalizada", "Custom image" },
            { "Icono original", "Original icon" },
            { "   ·   Oculto tras la flecha", "   ·   Hidden behind the arrow" },
            { "Cambiar imagen", "Change image" },
            { "Mostrar", "Show" },
            { "Ocultar", "Hide" },
            { "Mover", "Move" },

            // ajustes
            { "Ajustes", "Settings" },
            { "Barra de juegos", "Game bar" },
            { "La barra no saldrá al llevar el ratón al borde.\nTus juegos siguen aquí, en esta ventana.", "The bar won't appear at the screen edge.\nYour games stay here, in this window." },
            { "Posición de la barra", "Bar position" },
            { "Arriba", "Top" },
            { "Abajo", "Bottom" },
            { "Izquierda", "Left" },
            { "Derecha", "Right" },
            { "Tamaño", "Size" },
            { "Juegos visibles a la vez", "Games visible at once" },
            { "Todos", "All" },
            { "Forma", "Shape" },
            { "Cuadrado", "Square" },
            { "Rectangular", "Portrait" },
            { "Nombres de los juegos", "Game names" },
            { "Nunca", "Never" },
            { "Al pasar", "On hover" },
            { "Siempre", "Always" },
            { "Color", "Color" },
            { "General", "General" },
            { "Idioma", "Language" },
            { "Automático", "Automatic" },
            { "Abrir al iniciar Windows", "Start with Windows" },
            { "Actualizar automáticamente", "Update automatically" },
            { "Versión ", "Version " },
            { "  ·  falta el repositorio de GitHub", "  ·  GitHub repository missing" },
            { "Buscar actualizaciones", "Check for updates" },
            { "Buscando…", "Checking…" },
            { "Falta el repositorio: en config.ini pon github=usuario/GameBar", "Repository missing: add github=user/GameBar to config.ini" },
            { "Tienes la última versión (", "You have the latest version (" },
            { " descargada. Se instala sola en unos segundos.", " downloaded. It will install itself in a few seconds." },
            { "No se pudo comprobar: ", "Couldn't check: " },

            { "Aplicación", "App" },
            { "Tema", "Theme" },
            { " h jugadas", " h played" },
            { " min jugados", " min played" },
            { "hoy", "today" },
            { "ayer", "yesterday" },
            { "hace ", "" },
            { " días", " days ago" },
            { "Oscuro", "Dark" },
            { "Claro", "Light" },
            { "Steam y Epic Games", "Steam & Epic Games" },
            { "Admin", "Admin" },
            { "Añadir solos los juegos instalados", "Add installed games automatically" },
            { "Buscar juegos ahora", "Find games now" },
            { "No se encontró Steam ni Epic Games en este PC.", "Steam or Epic Games weren't found on this PC." },
            { " juego añadido.", " game added." },
            { " juegos añadidos.", " games added." },
            { " quitados (desinstalados).", " removed (uninstalled)." },
            { "No hay juegos nuevos.", "No new games." },
            { "Juegos añadidos de Steam/Epic: ", "Games added from Steam/Epic: " },

            // barra de tareas
            { "Personalizar la barra de tareas", "Customize the taskbar" },
            { "Tu barra se encarga de la barra de tareas: transparente, acrílico, color…\nYa no necesitas tener TranslucentTB abierto.", "GameBar styles your taskbar: transparent, acrylic, color…\nNo need to keep TranslucentTB open." },
            { "TranslucentTB también está abierto", "TranslucentTB is also running" },
            { "Ciérralo para que no choquen", "Close it so they don't clash" },
            { "Cerrar", "Close" },
            { "Situación", "Situation" },
            { "Estilo propio en esta situación", "Own style in this situation" },
            { "Cuando no hay ventanas encima de la barra.", "When no windows are over the taskbar." },
            { "Estilo", "Style" },
            { "No se usa con el estilo Normal", "Not used with the Normal style" },
            { "Opacidad", "Opacity" },
            { "Opaco siempre es 100 %", "Opaque is always 100 %" },
            { "Línea de la barra de tareas", "Taskbar line" },
            { "Motor: ExplorerTAP de TranslucentTB (código abierto, GPLv3).", "Engine: ExplorerTAP from TranslucentTB (open source, GPLv3)." },
            { "Escritorio", "Desktop" },
            { "Ventana abierta", "Window open" },
            { "Maximizada", "Maximized" },
            { "Inicio", "Start" },
            { "Búsqueda", "Search" },
            { "Vista de tareas", "Task view" },
            { "Normal", "Normal" },
            { "Opaco", "Opaque" },
            { "Transparente", "Clear" },
            { "Acrílico", "Acrylic" },
            { "Desenfoque", "Blur" },
            { "¿Dónde está TranslucentTB.exe?", "Where is TranslucentTB.exe?" },

            // diálogos y mensajes
            { "No se pudo abrir:\n", "Couldn't open:\n" },
            { "Imagen para ", "Image for " },
            { "Imágenes|*.jpg;*.jpeg;*.png;*.bmp", "Images|*.jpg;*.jpeg;*.png;*.bmp" },
            { "No se pudo usar esa imagen:\n", "Couldn't use that image:\n" },
            { "¿Quitar \"", "Remove \"" },
            { "\" de la barra?", "\" from the bar?" },
            { "Juegos (accesos directos o .exe)|*.lnk;*.url;*.exe", "Games (shortcuts or .exe)|*.lnk;*.url;*.exe" },
            { "No se pudieron leer los ajustes de la barra de tareas", "Couldn't read the taskbar settings" },
            { "TranslucentTB está abierto", "TranslucentTB is running" },
            { "No se encontró la barra de tareas", "Taskbar not found" },
            { "Falta Componentes\\ExplorerTAP.dll", "Componentes\\ExplorerTAP.dll is missing" },
            { "No se pudo cargar ExplorerTAP.dll", "Couldn't load ExplorerTAP.dll" },
            { "ExplorerTAP.dll no válido", "Invalid ExplorerTAP.dll" },
            { "Hay otra versión del componente activa en Windows. Reinicia el Explorador de Windows (o el PC) una vez.", "Another version of the component is active in Windows. Restart Windows Explorer (or the PC) once." },
            { "No se pudo conectar con la barra de tareas (0x", "Couldn't connect to the taskbar (0x" },
            { "La release no tiene ", "The release has no " },
            { ".exe adjunto", ".exe attached" },
            { "El archivo descargado no es válido", "The downloaded file is not valid" },
            { "No hay releases en ", "No releases in " },
            { " (o el repositorio es privado)", " (or the repository is private)" },
            { "Sin conexión con GitHub", "No connection to GitHub" },
            { "Sin repositorio", "No repository" },
            { "Respuesta no válida", "Invalid response" },
            { "La release no tiene versión (ej. v1.3.0)", "The release has no version (e.g. v1.3.0)" },
        };
    }

    // tema de la app: automático sigue a Windows ("Modo de aplicación predeterminado")
    static class Theme
    {
        public static bool IsLight(string t)
        {
            if (t == "light") return true;
            if (t == "dark") return false;
            try
            {
                var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
                return v is int && (int)v == 1;
            }
            catch { return false; }
        }
    }
}
