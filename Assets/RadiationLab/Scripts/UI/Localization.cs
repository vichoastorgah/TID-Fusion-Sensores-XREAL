using System;
using System.Collections.Generic;

namespace RadiationLab
{
    public enum Language { Spanish, English }

    /// <summary>Spanish (default) / English strings for the interface.</summary>
    public static class Localization
    {
        public static Language Current { get; private set; } = Language.Spanish;
        public static event Action Changed;

        public static void Toggle()
        {
            Current = Current == Language.Spanish ? Language.English : Language.Spanish;
            Changed?.Invoke();
        }

        public static string T(string key)
        {
            if (!s_Table.TryGetValue(key, out var pair)) return key;
            return Current == Language.Spanish ? pair.es : pair.en;
        }

        public static string T(string key, params object[] args) => string.Format(T(key), args);

        static readonly Dictionary<string, (string es, string en)> s_Table = new Dictionary<string, (string es, string en)>
        {
            ["title"] = ("Radiación ionizante · Uraninita (serie del U-238)", "Ionizing radiation · Uraninite (U-238 series)"),

            ["status.tracking"] = ("Seguimiento 6DoF estable", "6DoF tracking stable"),
            ["status.limited"] = ("Seguimiento limitado", "Tracking limited"),
            ["status.3dof"] = ("Solo 3DoF", "3DoF only"),
            ["status.noxr"] = ("Sin dispositivo XR (editor)", "No XR device (editor)"),
            ["status.anchor"] = (" · anclado", " · anchored"),

            ["reason.initializing"] = ("inicializando: mira a tu alrededor", "initializing: look around"),
            ["reason.relocalizing"] = ("relocalizando: vuelve a la zona inicial", "relocalizing: return to the area"),
            ["reason.light"] = ("poca luz", "insufficient light"),
            ["reason.features"] = ("pocas texturas visibles", "too few visual features"),
            ["reason.motion"] = ("movimiento demasiado rápido", "moving too fast"),
            ["reason.lost"] = ("seguimiento perdido", "tracking lost"),
            ["reason.not6dof"] = ("modo 6DoF no activo", "6DoF mode not active"),
            ["reason.no6dofhw"] = ("estas gafas no ofrecen 6DoF", "these glasses do not provide 6DoF"),
            ["reason.noxr"] = ("", ""),
            ["reason.noposition"] = ("el dispositivo no entrega posición", "the device reports no position"),
            ["diag"] = ("Gafas: {0} · modo {1} · posición: {2} · desplazamiento medido: {3:0.00} m",
                        "Glasses: {0} · mode {1} · position: {2} · measured displacement: {3:0.00} m"),
            ["diag.yes"] = ("sí", "yes"),
            ["diag.no"] = ("no", "no"),
            ["hint.3dofturn"] = ("Estas gafas entregan solo rotación (3DoF): la muestra gira lentamente para que la veas por todos lados.",
                                 "These glasses only provide rotation (3DoF): the specimen turns slowly so you can see every side."),

            ["hint.scan"] = ("Mira lentamente a tu alrededor para detectar superficies. Apunta con el controlador al suelo o a una mesa.",
                             "Look around slowly to detect surfaces. Point the controller at the floor or a table."),
            ["hint.found"] = ("Superficie detectada: {0}. Toca el controlador o pulsa «Colocar aquí».",
                              "Surface detected: {0}. Tap the controller or press “Place here”."),
            ["hint.noplanes"] = ("No se detectan superficies (iluminación, texturas). Puedes usar «Modo manual».",
                                 "No surfaces detected (lighting, texture). You can use “Manual mode”."),
            ["hint.manual"] = ("Modo manual: ajusta la altura hasta que la base toque la superficie real y confirma.",
                               "Manual mode: adjust the height until the base touches the real surface, then confirm."),
            ["hint.placed"] = ("Camina alrededor del frasco: está fijo en el espacio real. Para moverlo, apúntalo y toca.",
                               "Walk around the jar: it is fixed in real space. To move it, point at it and tap."),
            ["hint.moving"] = ("Apunta al suelo o a una mesa y toca para soltar el frasco.",
                               "Point at the floor or a table and tap to drop the jar."),
            ["btn.move"] = ("Mover", "Move"),
            ["toast.ready"] = ("Para seleccionar: apunta con el Beam Pro y toca su panel táctil (o pulsa el botón rojo).",
                               "To select: point with the Beam Pro and tap its touchpad (or press the red button)."),
            ["btn.compton"] = ("Compton", "Compton"),
            ["toast.compton.on"] = ("Efecto Compton activado: se repite cada pocos segundos.", "Compton effect on: it repeats every few seconds."),
            ["toast.compton.off"] = ("Efecto Compton desactivado.", "Compton effect off."),
            ["hint.compton"] = ("Compton: el fotón γ (blanco) choca con un electrón; el γ' dispersado (rosa) sigue con menos energía y el electrón (verde) sale despedido.",
                                "Compton: the γ photon (white) hits an electron; the scattered γ' (pink) continues with less energy and the electron (green) recoils."),
            ["compton.in"] = ("γ {0:0} keV ({1})", "γ {0:0} keV ({1})"),
            ["compton.out"] = ("γ' {0:0} keV · θ = {1:0}°", "γ' {0:0} keV · θ = {1:0}°"),
            ["compton.e"] = ("e<sup>-</sup> {0:0} keV", "e<sup>-</sup> {0:0} keV"),
            ["compton.hit"] = ("Dispersión Compton", "Compton scattering"),
            ["toast.placed"] = ("Colocado. Queda fijo en el espacio real.", "Placed. It stays fixed in real space."),
            ["toast.moving"] = ("Moviendo: apunta a una superficie y toca para soltar.", "Moving: point at a surface and tap to drop."),
            ["toast.nosurface"] = ("No hay superficie ahí. Apunta al suelo o a una mesa.", "No surface there. Point at the floor or a table."),
            ["toast.manual"] = ("No se detectan superficies: usa Altura + / − y toca para soltar.", "No surfaces detected: use Height + / − and tap to drop."),
            ["toast.snapped"] = ("Ajustado al suelo detectado.", "Adjusted to the detected floor."),
            ["hint.degraded"] = ("Seguimiento inestable: muévete despacio. La muestra se atenúa hasta recuperarlo.",
                                 "Tracking unstable: move slowly. The specimen dims until tracking recovers."),
            ["hint.3dof"] = ("Estas gafas solo ofrecen 3DoF: el objeto no puede quedar anclado al caminar. Usa gafas con 6DoF (p. ej. Air 2 Ultra o One Pro con XREAL Eye).",
                             "These glasses only provide 3DoF: the object cannot stay anchored while walking. Use 6DoF glasses (e.g. Air 2 Ultra or One Pro with XREAL Eye)."),

            ["kind.floor"] = ("suelo (con pedestal)", "floor (on pedestal)"),
            ["kind.table"] = ("mesa", "table"),

            ["btn.place"] = ("Colocar aquí", "Place here"),
            ["btn.manual"] = ("Modo manual", "Manual mode"),
            ["btn.auto"] = ("Detección auto", "Auto detect"),
            ["btn.up"] = ("Altura +", "Height +"),
            ["btn.down"] = ("Altura −", "Height −"),
            ["btn.reposition"] = ("Reubicar", "Reposition"),
            ["btn.info"] = ("Información", "Information"),
            ["btn.reset"] = ("Reiniciar", "Reset"),
            ["btn.scale"] = ("Escala {0}:1", "Scale {0}:1"),
            ["btn.lang"] = ("EN", "ES"),
            ["btn.close"] = ("Cerrar", "Close"),
            ["btn.menu"] = ("Menú", "Menu"),

            ["placard"] = ("<b>URANINITA</b>  UO<sub>2</sub>\n<size=62%>Serie del U-238 · α β γ · representación conceptual</size>",
                           "<b>URANINITE</b>  UO<sub>2</sub>\n<size=62%>U-238 series · α β γ · conceptual representation</size>"),

            ["info.title"] = ("Qué estás viendo", "What you are seeing"),
            ["info.body"] = (
                "<b>Representación conceptual.</b> La radiación real es invisible. Cada trazo es ilustrativo: el número de partículas, su velocidad (enormemente ralentizada) y su grosor se eligieron para poder verlas. No son mediciones ni valores de dosis.\n\n" +
                "<color=#FF8A4C><b>α Alfa</b></color> — núcleos de helio. Ionizan intensamente y recorren solo unos 3–7 cm de aire (4,2–7,7 MeV en la serie del U-238). Ninguna atraviesa el vidrio ni una hoja de papel.\n\n" +
                "<color=#4CC8FF><b>β Beta</b></color> — electrones con un espectro continuo de energía; sus trayectorias son irregulares por la dispersión. Unos milímetros de vidrio detienen casi todos; solo los más energéticos (Bi-214, Pa-234m) lo atraviesan.\n\n" +
                "<color=#B79CFF><b>γ Gamma</b></color> — fotones de alta energía. Atraviesan el vidrio casi sin interactuar y se dispersan en todas direcciones: su densidad disminuye con la distancia (ley del inverso del cuadrado). Se blindan con materiales densos como el plomo.\n\n" +
                "<size=85%>Supuesto: uraninita natural (UO<sub>2</sub>) en equilibrio secular con su serie de desintegración, en un frasco sellado de vidrio de 3 mm. Escala de demostración {0}:1 (frasco y alcances). Colores convencionales.</size>",
                "<b>Conceptual representation.</b> Real radiation is invisible. Every track is illustrative: particle numbers, speed (slowed down enormously) and thickness were chosen so they can be seen. They are not measurements or dose values.\n\n" +
                "<color=#FF8A4C><b>α Alpha</b></color> — helium nuclei. Strongly ionizing, they travel only about 3–7 cm in air (4.2–7.7 MeV in the U-238 series). None get through the glass or a sheet of paper.\n\n" +
                "<color=#4CC8FF><b>β Beta</b></color> — electrons with a continuous energy spectrum; their paths are irregular because of scattering. A few millimetres of glass stop almost all of them; only the most energetic (Bi-214, Pa-234m) get through.\n\n" +
                "<color=#B79CFF><b>γ Gamma</b></color> — high-energy photons. They cross the glass almost without interacting and spread in every direction: their density falls with distance (inverse-square law). Dense materials such as lead shield them.\n\n" +
                "<size=85%>Assumption: natural uraninite (UO<sub>2</sub>) in secular equilibrium with its decay series, in a sealed jar with 3 mm glass walls. Demonstration scale {0}:1 (jar and ranges). Conventional colours.</size>"),
        };
    }
}
