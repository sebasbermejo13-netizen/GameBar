<p align="center"><img src="docs/banner.png" alt="GameBar" width="100%"></p>

<p align="center">
  <a href="https://github.com/sebasbermejo13-netizen/GameBar/releases/latest"><b>⬇ Descargar la última versión</b></a> ·
  <a href="#2-descargar-e-instalar">Cómo instalar</a> ·
  <a href="#3-primer-uso">Primer uso</a> ·
  <a href="#8-consumo-casi-cero">Consumo</a>
</p>

# GameBar

Lanzador de juegos para Windows, **minimalista y estilo consola**. Lleva el ratón al borde de la pantalla —con el escritorio a la vista— y tus juegos aparecen volando. Un clic y a jugar.

<p align="center"><img src="docs/demo-barra.gif" alt="La barra de juegos apareciendo desde el borde superior" width="900"></p>

- **Barra de juegos** que sale desde el borde que elijas: tarjetas cuadradas o verticales, nombres, flechas y desplazamiento.
- **Ventana de inicio estilo consola** (PS5 / Switch): jugar, cambiar carátula, renombrar, ocultar, ordenar arrastrando.
- **Ordena también desde la barra**: mantén pulsado un juego y muévelo a un lado.
- **Abrir como administrador, juego a juego**: botón **Admin** en los que lo necesiten.
- **Juegos de Steam y Epic añadidos solos** (también con el launcher nuevo de Epic), con la carátula oficial de cada tienda. Si desinstalas uno, desaparece solo.
- **Portadas que se actualizan solas**: cuando un juego estrena portada (nueva temporada de Fortnite, Apex…), GameBar pone la nueva. Si pusiste la tuya, no se toca.
- **Tiempo de juego**: el de Steam y Epic lo leen de sus launchers; el resto lo apunta GameBar cuando cierras el juego.
- **Barra de tareas personalizada** (transparente, acrílico, desenfoque, color…) sin tener TranslucentTB abierto.
- **Tema claro, oscuro o automático**, en **español o inglés**.
- **Actualizaciones automáticas** desde este repositorio.
- **Consumo casi cero** en reposo: no vigila nada que no haga falta (ver [sección 8](#8-consumo-casi-cero)).

### Así se ve

<p align="center"><img src="docs/demo-ventana.gif" alt="La ventana de GameBar pasando de un juego a otro" width="640"></p>

| Ventana de inicio | Tema claro |
|---|---|
| <img src="docs/ventana.png" alt="Ventana de inicio" width="100%"> | <img src="docs/claro.png" alt="Tema claro" width="100%"> |
| **Ajustes de la barra** | **Renombrar: se escribe sobre el título** |
| <img src="docs/ajustes.png" alt="Ajustes de la barra" width="100%"> | <img src="docs/renombrar.png" alt="Renombrar" width="100%"> |
| **Barra de tareas** | **Aplicación: tema, idioma, actualizaciones** |
| <img src="docs/ajustes-tareas.png" alt="Barra de tareas" width="100%"> | <img src="docs/ajustes-app.png" alt="Ajustes de la aplicación" width="100%"> |

🎬 Vídeos en HD: [la barra](docs/demo-barra.mp4) · [la ventana](docs/demo-ventana.mp4)

> Las capturas usan mi biblioteca real. Las carátulas y los nombres de los juegos pertenecen a sus respectivos dueños; GameBar no tiene relación con ellos.

---

## 1. Requisitos

| Qué | Para qué | ¿Obligatorio? |
|---|---|---|
| Windows 10 u 11 (64 bits) | Ejecutar el programa | Sí |
| .NET Framework 4.8 | Ya viene instalado en Windows 10/11 | Sí (normalmente ya lo tienes) |
| Steam / Epic Games | Añadir sus juegos solos | No |

No hace falta instalar nada más: ni TranslucentTB, ni runtimes, ni permisos de administrador.

---

## 2. Descargar e instalar

1. Descarga **`GameBar.zip`** de la [última versión](https://github.com/sebasbermejo13-netizen/GameBar/releases/latest) (o **Code → Download ZIP**).
2. **Antes de descomprimir**: clic derecho en el `.zip` → **Propiedades** → marca **Desbloquear** → **Aceptar**.
   (Si no lo haces, Windows puede bloquear el programa por venir de internet.)
3. Descomprime la carpeta donde quieras, por ejemplo `D:\GameBar` o `Documentos\GameBar`.
   - No la pongas en `Archivos de programa`: GameBar guarda tus juegos y ajustes en su propia carpeta y ahí Windows no le deja escribir.
4. Abre **`GameBar.exe`**. Aparece un icono junto al reloj: **clic izquierdo** abre la ventana, **clic derecho** el menú.
   - Si sale *"Windows protegió su PC"*: **Más información → Ejecutar de todas formas** (ver abajo).
5. En **⚙ → Aplicación** activa **Abrir al iniciar Windows** si quieres tenerlo siempre a mano.

No hay instalador: la carpeta es el programa. Para desinstalarlo, cierra GameBar (clic derecho en el icono → **Salir**) y borra la carpeta.

### ¿Por qué Windows dice "Windows protegió su PC"?

Es el filtro SmartScreen de Windows. Salta con **cualquier programa nuevo que no tenga firma digital de pago**, aunque sea totalmente seguro: todavía no tiene "reputación" en Windows. No significa que tenga un virus.

Para que puedas comprobarlo tú mismo:

- **El código es abierto**: todo está en la carpeta `src`. Si prefieres no fiarte del `.exe`, compílalo tú con `compilar.bat` (ver [sección 10](#10-compilar-desde-el-código)).
- **Comprueba que el archivo no fue modificado**: en PowerShell ejecuta
  `Get-FileHash "GameBar.exe" -Algorithm SHA256`
  y compara con este valor (versión 1.3.1):
  `1ab3f5754d4eb2a6bc5f5706546df1e4fbc2afe69096464889e24293df76f752`
- GameBar no pide permisos de administrador y no instala nada fuera de su carpeta. Solo se conecta a internet para mirar si hay una versión nueva en GitHub (puedes desactivarlo) y para descargar las carátulas de tus juegos de Steam y Epic.

---

## 3. Primer uso

1. **Añade juegos**, como prefieras:
   - Arrastra accesos directos (del escritorio, del menú Inicio…) a la **ventana** o a la **barra**: en la barra se abre un hueco **+** donde los sueltes.
   - Botón **+** de la ventana.
   - **Steam y Epic**: se añaden solos (⚙ → GameBar → *Añadir solos los juegos instalados*).
2. **Pon carátulas**: **Cambiar imagen** en la ventana (mejor verticales, 600×900). Las de Steam y Epic se ponen solas y se actualizan cuando el juego cambia de portada.
3. **Organiza**: arrastra las tarjetas de la fila (o en la barra de arriba) para ordenarlas, **Ocultar** para que un juego quede siempre tras la flecha, y clic en el **nombre** (o **F2**) para renombrarlo. **Admin** hace que ese juego se abra como administrador (no hace falta en los de Steam y Epic).
4. Lleva el ratón al **borde de arriba** de la pantalla (o el que elijas) con el escritorio a la vista: ¡ahí está tu barra!

Atajos en la ventana:

| Acción | Cómo |
|---|---|
| Jugar | Enter (o clic en la tarjeta ya elegida) |
| Elegir juego | ← → |
| Mover el juego elegido | Ctrl + ← → (o arrastrar) |
| Renombrar | F2 o clic en el título |
| Ocultar / mostrar | O |
| Cambiar imagen | E |
| Quitar | Supr |
| Cerrar | Esc |

---

## 4. La barra de juegos

- **Sale solo si se ve el escritorio** en el borde: nunca molesta mientras usas otras ventanas o juegas.
- **Posición**: arriba, abajo, izquierda o derecha. **Tamaño** de 80 a 260 px.
- **Forma**: cuadrada o vertical (tipo carátula). **Nombres**: nunca, al pasar el ratón o siempre.
- **Juegos visibles a la vez**: el resto queda tras las flechas (pasa el ratón por encima o usa la rueda).
- **Varios monitores**: sale en el monitor donde lleves el ratón al borde.
- Clic izquierdo en un juego para abrirlo, clic derecho para abrir la ventana.
- Se puede **desactivar** (⚙ → GameBar o clic derecho en el icono del reloj) y entonces no consume nada.

---

## 5. Barra de tareas (TranslucentTB integrado)

En **⚙ → Barra de tareas** activa **Personalizar la barra de tareas** y elige, para cada situación (escritorio, ventana abierta, maximizada, menú Inicio, búsqueda, vista de tareas):

- **Estilo**: normal, opaco, transparente, acrílico o desenfoque.
- **Color** y **opacidad**, y si se ve la línea de la barra.

Si ya usabas TranslucentTB, GameBar importa tus ajustes la primera vez y lo cierra: ya no hace falta tenerlo abierto. Usa el mismo motor (`ExplorerTAP.dll`, de TranslucentTB, código abierto).

---

## 6. Aplicación: tema, idioma y arranque

**⚙ → Aplicación**:

- **Tema**: automático (sigue al modo de Windows), oscuro o claro.
- **Idioma**: automático (el de Windows), español o inglés.
- **Abrir al iniciar Windows**. Si lo desactivas desde el Administrador de tareas, GameBar lo detecta; y si mueves la carpeta, la ruta se corrige sola.
- **Actualizaciones**: automáticas o con el botón **Buscar actualizaciones**.

---

## 7. Actualizar a una versión nueva

**Automático:** GameBar mira este repositorio al minuto de arrancar y luego cada 6 horas. Si hay una versión nueva, la descarga y, con la barra cerrada, se reemplaza y se vuelve a abrir sola (te avisa junto al reloj). Se desactiva en **⚙ → Aplicación**.

**Tus cosas no se tocan** al actualizar: juegos, carátulas, orden, nombres, tiempo de juego y ajustes se quedan como están.

---

## 8. Consumo casi cero

GameBar está pensado para estar siempre abierto sin notarse:

| Qué | Cómo lo hace |
|---|---|
| Saber cuándo sacar la barra | Mira la posición del ratón cada 50 ms, solo mientras el borde se puede ver |
| Jugando a pantalla completa | Windows le avisa al cambiar de ventana y la barra **deja de vigilar** el ratón |
| Juegos instalados | **Avisos de Windows** cuando cambian las carpetas de Steam/Epic: nada de revisar cada X minutos |
| Tiempo de juego | Steam y Epic ya lo cuentan (se lee al abrir la ventana); para el resto, Windows avisa al cerrar el juego |
| Portadas nuevas | Se miran solo cuando el launcher cambia su lista (al actualizar el juego o abrir Epic): sin consultas periódicas |
| Animaciones | Al ritmo de tu monitor (60, 144, 165 Hz…) y solo mientras algo se mueve |
| Ventana de inicio | Proceso aparte: cerrada, no ocupa nada |

En reposo: **0 % de CPU y memoria estable**.

---

## 9. Estructura de la carpeta

```
GameBar.exe                 el programa
config.ini                  tus ajustes (se crea solo)
barra_tareas.json           estilo de la barra de tareas (mismo formato que TranslucentTB)
Juegos\                     tus accesos directos y carátulas (Nombre.jpg / .png)
  orden.txt                 orden de los juegos
  ocultos.txt               juegos ocultos tras la flecha
  administrador.txt         juegos que se abren como administrador
  nombres.txt               nombres personalizados
  importados.txt            juegos añadidos de Steam/Epic
  tiempo.txt                tiempo de juego (los que no son de Steam ni Epic)
Componentes\ExplorerTAP.dll motor de la barra de tareas (de TranslucentTB)
src\                        código fuente (C# WinForms)
```

---

## 10. Compilar desde el código

Ejecuta **`compilar.bat`**. Usa el compilador de C# que ya trae Windows (.NET Framework 4.8): no hace falta instalar Visual Studio ni nada más. Deja `GameBar.exe` en la carpeta.

### Publicar una versión nueva (para el autor)

1. Sube el número en `src/App.cs` (`AssemblyVersion` y `AssemblyFileVersion`, por ejemplo `1.3.0.0`).
2. Ejecuta `compilar.bat`.
3. **Releases → Draft a new release** con la etiqueta **`v1.3.0`** y adjunta **`GameBar.exe`** (lo que descargan las actualizaciones automáticas) y **`GameBar.zip`** (para quien instala por primera vez).

---

## Créditos y licencias

- **GameBar**: licencia MIT (ver `LICENSE`).
- **Barra de tareas**: `Componentes/ExplorerTAP.dll` es de [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) (versión 2026.2), software libre bajo **GPLv3**. Su licencia está en `Componentes/LICENCIA-GPLv3.txt` y su código fuente en su repositorio.
- **Fuente**: [Plus Jakarta Sans](https://github.com/tokotype/PlusJakartaSans), licencia SIL Open Font License (ver `LICENCIA-FUENTE.txt`).
