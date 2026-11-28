# TID 2026-2 · Fusión de sensores: Radiation Lab en XREAL One Pro

Aplicación de realidad mixta para **XREAL One Pro + XREAL Beam Pro** desarrollada en el Taller de Investigación Dirigida
*«Fusión de sensores: cámara Compton simulada y cámara óptica convencional para localización e identificación de fuentes»*
(Universidad Adolfo Ibáñez, segundo semestre 2026).

La aplicación muestra un espécimen de uraninita dentro de un frasco sellado, **anclado al espacio real con seguimiento 6DoF**.
Se ven sus trayectorias de radiación α, β y γ, calculadas con modelos físicos, y una demostración de **dispersión Compton**
con cinemática relativista exacta.

| | |
|---|---|
| **Autor** | Vicente Astorga Hernández · Ingeniería Civil Informática e Industrial |
| **Profesor guía** | Cristian Fuentes Rojas |
| **Profesor co-guía** | Andrés Peters Rivas |
| **Informe final** | [`Informe_Final/Informe_Final_TID_2026-2.pdf`](Informe_Final/Informe_Final_TID_2026-2.pdf) |
| **APK listo para instalar** | [Releases → v2.1](../../releases/latest) |

---

## Opción A: probar la aplicación en los lentes (≈5 minutos, sin Unity)

**Requisitos:** XREAL Beam Pro y lentes XREAL One Pro. No se necesita el accesorio XREAL Eye.

1. **Descargar el APK** desde [Releases](../../releases/latest):
   - `TID-2.1-RadiationLab-Compton.apk`: versión final, con la demostración Compton.
   - `TID-2.0-RadiationLab_STABLE_6DoF_2026-11-26.apk`: versión estable verificada en el dispositivo. Úsela si la 2.1 presenta algún problema.
2. **Instalar en el Beam Pro**, de una de estas dos formas:
   - **Sin computador:** copie el APK al Beam Pro (cable USB, Google Drive o correo), ábralo desde el gestor de archivos y
     acepte *«Permitir instalar aplicaciones de esta fuente»*.
   - **Con computador (adb):** active la *Depuración USB* en el Beam Pro (Ajustes → Acerca del dispositivo → tocar 7 veces
     *Número de compilación* → Opciones de desarrollador → Depuración USB), conéctelo y ejecute:
     ```powershell
     adb install -r TID-2.1-RadiationLab-Compton.apk
     ```
3. **Conectar los XREAL One Pro** al Beam Pro y abrir la aplicación **«TID 2.0»** (paquete `com.tuuniversidad.tid20`).
   Se instala junto a otras versiones sin reemplazarlas.

### Qué debería ver

- Alrededor de 1 segundo después de abrir la aplicación, el frasco aparece **a 1,3 m frente a usted**, sobre un pedestal, con la radiación activa.
  Si los lentes detectan el piso, el pedestal se asienta sobre él.
- Puede **caminar alrededor del frasco**: permanece fijo en la habitación. También puede agacharse para verlo desde abajo.
- Panel en la esquina inferior izquierda, con los botones **Mover**, **α**, **β**, **γ**, **Compton** e **Información**.
  Para seleccionar, apunte con el rayo y **toque la pantalla (touchpad) del Beam Pro**.
- **Compton** activa un evento de dispersión cada ~9 s, con las energías del fotón incidente, del fotón dispersado y del electrón.
- **Diagnóstico:** al tocar la línea de estado del panel se muestran el modo de seguimiento (3DoF/6DoF), el desplazamiento
  medido, los FPS y el estado de cada tipo de radiación.

---

## Opción B: abrir y compilar el proyecto en Unity

**Requisitos**

- [Unity Hub](https://unity.com/download) con **Unity 2022.3.62f3 LTS** y el módulo **Android Build Support**
  (incluye OpenJDK y Android SDK/NDK).
- **XREAL SDK for Unity 3.1.0** (archivo `com.xreal.xr.tar.gz`, ~248 MB). No se incluye en el repositorio por su tamaño y
  su licencia. Se descarga desde el sitio oficial de XREAL: [docs.xreal.com · XREAL SDK 3.1.0](https://docs.xreal.com/Release%20Note/XREAL%20SDK%203.1.0)
  o [developer.xreal.com/download](https://developer.xreal.com/download).

> Se utiliza Unity 2022.3 LTS porque es la versión compatible con todas las bibliotecas del proyecto: XREAL SDK 3.1.0,
> AR Foundation 5.1.6 y XR Interaction Toolkit 2.6.5.

**Pasos**

1. Obtener el proyecto **en una carpeta de ruta corta** (por ejemplo, `C:\TID`). Algunos archivos de ejemplo de Unity
   tienen rutas largas, y Windows limita las rutas a 260 caracteres:
   ```powershell
   git clone -c core.longpaths=true https://github.com/vichoastorgah/TID-Fusion-Sensores-XREAL.git C:\TID
   ```
   También puede usar *Code → Download ZIP* en GitHub y descomprimir en `C:\TID`.
2. Copiar el SDK descargado en **`Packages/com.xreal.xr.tar.gz`**. El nombre y la ubicación deben ser exactamente esos,
   porque `Packages/manifest.json` lo referencia con esa ruta relativa.
3. En Unity Hub: **Add → Add project from disk** y seleccionar la carpeta del repositorio. La primera apertura tarda
   varios minutos, porque Unity descarga los paquetes y crea la carpeta `Library/`.
4. Abrir la escena **`Assets/RadiationLab/Scenes/RadiationLab.unity`**. Con *Play* se puede ver la escena en el editor,
   sin lentes.
5. Compilar el APK: **File → Build Settings → Android → Switch Platform** y luego el menú
   **Radiation Lab → 3. Build Android APK**. El resultado queda en `Builds/TID-2.1-RadiationLab-Compton.apk`.

Compilación por línea de comandos (con Unity cerrado):

```powershell
& "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath "C:\TID" -buildTarget Android -executeMethod RadiationLab.EditorTools.RadLabBuilder.BatchEverything -logFile build.log
```

`BatchEverything` regenera la escena y los materiales, ejecuta la validación y compila el APK.

---

## Opción C: verificar los resultados del informe

| Verificación | Cómo ejecutarla | Resultado |
|---|---|---|
| Validación estática (31 verificaciones: escena, configuración, *shaders*, física de α/β/γ y cinemática Compton) | Menú **Radiation Lab → 2. Render Validation Views** | `Builds/Validation/validation_report.txt` y los renders |
| Prueba de integración (colocación, recorrido de 360°, botones, Compton) | **Window → General → Test Runner → PlayMode → Run All** | Prueba `Scene_Runs_Places_And_Stays_World_Locked` |

```powershell
& "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" -batchmode -projectPath "C:\TID" -buildTarget Android -runTests -testPlatform PlayMode -testResults "C:\TID\Builds\Validation\playmode_results.xml" -logFile tests.log
```

---

## Estructura del repositorio

```
Assets/
  RadiationLab/                 Módulo principal (código propio)
    Scripts/App/                Flujo de la aplicación
    Scripts/XR/                 Entrada, colocación, anclas, seguimiento, puente Android
    Scripts/Exhibit/            Frasco, emisor de radiación (GPU) y demostración Compton
    Scripts/Core/               Física (Geiger, Katz–Penfold, Compton), geometría y mallas
    Scripts/UI/                 Panel, puntero, ficha científica y diagnóstico
    Shaders/                    7 shaders propios compatibles con renderizado estéreo
    Editor/                     Generador de escena/APK y validación automática
    Tests/                      Prueba de integración (PlayMode)
    Scenes/RadiationLab.unity   Escena principal (generada por el script del editor)
  ComptonReconstruccionAR (1).cs  Versión anterior (TID 1.4): reconstrucción Compton por retroproyección
Packages/                       manifest.json (aquí va com.xreal.xr.tar.gz, ver Opción B)
ProjectSettings/                Configuración de Unity (Android, XR, calidad)
Informe_Final/                  Informe final en PDF, su fuente HTML y las figuras
HANDOFF.md                      Notas técnicas de desarrollo: causas raíz y matriz de verificación
RadiationLab_README.md          Documento de diseño de la versión 2.0, previo a las pruebas en el dispositivo
```

## Solución de problemas

| Problema | Solución |
|---|---|
| `Filename too long` al clonar o descomprimir | Use una carpeta de ruta corta (`C:\TID`) y clone con `-c core.longpaths=true` (Opción B, paso 1). |
| Unity indica que no encuentra `com.xreal.xr` | Falta `Packages/com.xreal.xr.tar.gz` (Opción B, paso 2). |
| Unity pide actualizar o cambiar de versión | Abra el proyecto con **2022.3.62f3**. Otras versiones 2022.3 pueden funcionar; Unity 6 no es compatible con estas bibliotecas. |
| Los botones no responden en los lentes | Seleccione tocando la **pantalla del Beam Pro**, que funciona como touchpad. El botón físico lateral puede no estar disponible, según el sistema. |
| El objeto se mueve junto con la cabeza | Revise en el diagnóstico si el modo es 3DoF. En ese caso, el frasco gira lentamente para poder verse por todos lados. |
| La aplicación no aparece en el Beam Pro | Busque el ícono **«TID 2.0»**. |

## Licencia y créditos

Código del módulo `Assets/RadiationLab` y del informe: © 2026 Vicente Astorga Hernández. Uso académico.
XREAL SDK, Unity, AR Foundation, XR Interaction Toolkit y TextMesh Pro pertenecen a sus respectivos autores y se rigen
por sus propias licencias.
