using System.Collections.Generic;

// =====================================================================================
//  TutorialSteps — THE TEXT OF THE GUIDED TOUR. Edit this file to change what it says.
//
//  Each step is one "speech bubble" (the caption card under the big screen):
//
//      Obj(Shot.Earth, "earth", true,          <- what the screen shows and highlights
//        "Title in English",
//        "Body text in English",
//        "Titre en français",
//        "Texte en français"),
//
//  * Change the four strings to change what a step says. Keep the quotes and the comma at the end.
//  * Delete a whole step (from its first line to its closing "),") to remove it.
//  * Copy a step and paste it somewhere else in the list to add one. Steps run top to bottom.
//  * The step counter ("Step 3 / 15") updates by itself.
//
//  What each kind of step shows on the big screen:
//    S(Shot.Wide, Target.None, ...)        a wide view, nothing highlighted
//    S(Shot.Panels, Target.None, ...)      all three info panels, nothing highlighted
//    Page(0, ...) / Page(1, ...)           the controls list: 0 = VR headset, 1 = keyboard and mouse
//    Obj(shot, "name", ellipse, ...)       highlights an object: "satellite", "earth", "sun" or "sunLabel"
//                                          (ellipse true = round highlight, false = rectangle)
//    WholePanel(POS / EVENTS / TIME, ...)  highlights one whole panel
//    Map(...)                              zooms on the ground track map (4th panel)
//    Lines(panel, first, last, ...)        zooms on one panel and highlights lines first..last
//                                          (line 0 is the panel's title, line 1 the first line under it)
//
//  The controls lists themselves are PageVr / PageKeyboard in TutorialController.cs.
// =====================================================================================

public partial class TutorialController
{
    static List<Step> BuildSteps()
    {
        const int POS = 0, EVENTS = 1, TIME = 2;
        return new List<Step>
        {
            // ---- 1-3: welcome and controls --------------------------------------------
            S(Shot.Wide, Target.None,
              "Welcome to EOSAT-1",
              "EOSAT-1 is a small Earth-imaging satellite. This tour walks you through the simulator in about 16 steps. Next: A or Right arrow. Back: X or Left arrow. Leave any time with the menu button or Esc.",
              "Bienvenue sur EOSAT-1",
              "EOSAT-1 est un petit satellite d'imagerie de la Terre. Cette visite présente le simulateur en environ 16 étapes. Suivant : A ou flèche droite. Retour : X ou flèche gauche. Quittez à tout moment avec le bouton menu ou Échap."),
            Page(0,
              "Controls: VR headset",
              "Everything on the controllers. You can see this list again any time from the pause menu (menu button > KEYBINDS).",
              "Commandes : casque RV",
              "Tout ce que font les manettes. Retrouvez cette liste à tout moment dans le menu pause (bouton menu > TOUCHES)."),
            Page(1,
              "Controls: keyboard and mouse",
              "The same controls without a headset. Esc opens the pause menu.",
              "Commandes : clavier et souris",
              "Les mêmes commandes sans casque. Échap ouvre le menu pause."),

            // ---- 4-7: the scene ---------------------------------------------------------
            S(Shot.Satellite, Target.None,
              "The satellite",
              "EOSAT-1 flies about 500 km up. After launch it unfolds two solar wings and its radio antenna. The camera on its bottom face points at the Earth.",
              "Le satellite",
              "EOSAT-1 vole à environ 500 km d'altitude. Après le lancement, il déplie deux panneaux solaires et son antenne radio. La caméra sur sa face du dessous vise la Terre."),
            Obj(Shot.Earth, "earth", true,
              "The Earth and the orbit",
              "The satellite circles the Earth at about 7.6 km/s, so one lap (an orbit) takes roughly 95 minutes.",
              "La Terre et l'orbite",
              "Le satellite tourne autour de la Terre à environ 7,6 km/s : un tour (une orbite) dure environ 95 minutes."),
            S(Shot.Sun, Target.None,
              "The Sun and direction lines",
              "The Sun powers the satellite through its solar wings. Once per lap it passes into the Earth's shadow (an eclipse) and runs on batteries. The yellow line points to the Sun, the blue one to the Earth (hidden in the inside view), and a green one to the ground station while it is connected. Toggle them with Y or L.",
              "Le Soleil et les lignes de direction",
              "Le Soleil alimente le satellite par ses panneaux solaires. À chaque tour, il passe dans l'ombre de la Terre (une éclipse) et fonctionne sur batteries. La ligne jaune pointe vers le Soleil, la bleue vers la Terre (cachée en vue intérieure), et une verte vers la station au sol quand elle est connectée. Affichez-les avec Y ou L."),
            S(Shot.Wide, Target.None,
              "Cameras, and tumbling",
              "Free camera: orbit around the satellite with the left stick and zoom with the grips. Hold B (then point with the right controller) or E to open the camera wheel and pick another view, such as the onboard camera that looks out through its imager. Right after launch the satellite tumbles; to avoid motion sickness the view blurs, a warning appears and recordings fast-forward until it settles.",
              "Caméras, et la culbute",
              "Caméra libre : tournez autour du satellite avec le joystick gauche et zoomez avec les poignées. Maintenez B (puis visez avec la manette droite) ou E pour ouvrir la roue des caméras et choisir une autre vue, comme la caméra de bord qui regarde par son imageur. Juste après le lancement, le satellite culbute : pour éviter le mal des transports, la vue devient floue, un avertissement s'affiche et les enregistrements avancent rapidement jusqu'à ce qu'il se stabilise."),

            // ---- 8-11: position & attitude panel ----------------------------------------
            S(Shot.Panels, Target.None,
              "The info panels",
              "Four panels float next to the satellite: position and attitude, timing and playback, events and satellite status, and a ground track map. Toggle them all with X or I (keys 1-4: one at a time).",
              "Les panneaux d'information",
              "Quatre panneaux flottent près du satellite : position et attitude, temps et lecture, événements et état du satellite, et une carte de la trace au sol. Affichez-les avec X ou I (touches 1 à 4 : un seul)."),
            Map(
              "Ground track map",
              "The fourth panel, under the satellite: a world map. The white arrow is the satellite and points where it's heading. Orange is the expected track (blue dashes where it will be in eclipse), grey dashes are the last 90 minutes, and the shading is night. Stations turn green while connected.",
              "Carte de la trace au sol",
              "Le quatrième panneau, sous le satellite : une carte du monde. La flèche blanche est le satellite et pointe vers où il va. L'orange est la trace prévue (tirets bleus pendant l'éclipse), les tirets gris les 90 dernières minutes, et l'ombre la nuit. Les stations deviennent vertes quand elles sont connectées."),
            Lines(POS, 1, 4,
              "Where it is",
              "r is the position in km on an Earth-centred grid that doesn't spin with the Earth (ECI). Below it: speed v in km/s and the latitude/longitude of the point directly below. Altitude is on the map panel.",
              "Où il est",
              "r est la position en km sur une grille centrée sur la Terre qui ne tourne pas avec elle (ECI). Dessous : vitesse v en km/s et latitude/longitude du point juste en dessous. L'altitude est sur le panneau de la carte."),
            Lines(POS, 5, 9,
              "Which way it faces",
              "The quaternion is four numbers describing the satellite's orientation. Rate is how fast it spins (over ~1 °/s shows TUMBLING). AOCS is the attitude control system's mode; pointing NADIR means the camera aims straight down.",
              "Vers où il pointe",
              "Le quaternion, ce sont quatre nombres qui décrivent l'orientation du satellite. La vitesse indique à quel point il tourne (au-delà de ~1 °/s : CULBUTE). SCAO est le mode du contrôle d'attitude ; pointage NADIR veut dire que la caméra vise tout droit vers le bas."),
            Lines(POS, 10, 14,
              "Directions and alignment",
              "Arrows to the Sun and Earth as seen from the satellite's own axes. GMST is how far the Earth has rotated. Imager alignment near 1.000 means the camera is looking straight down.",
              "Directions et alignement",
              "Flèches vers le Soleil et la Terre vues depuis les axes du satellite. Le GMST indique de combien la Terre a tourné. Un alignement de l'imageur proche de 1,000 veut dire que la caméra regarde tout droit vers le bas."),

            // ---- 12: timing panel -------------------------------------------------------
            Lines(TIME, 1, 7,
              "Timing and playback",
              "Data source (recorded file or live), play/pause and speed (x30 = 30 mission seconds per real second), mission time since separation (T+), progress bar, the next event with a countdown, and the UTC clock.",
              "Temps et lecture",
              "Source des données (fichier ou direct), lecture/pause et vitesse (x30 = 30 secondes de mission par seconde réelle), temps de mission depuis la séparation (T+), barre de progression, prochain événement avec compte à rebours, et horloge UTC."),

            // ---- 13-14: events panel ----------------------------------------------------
            Lines(EVENTS, 1, 8,
              "Satellite status",
              "Mission phase and mode, sunlight or eclipse, and ground station contact. Then the deployments: each solar wing (STOWED, DEPLOYING, DEPLOYED with a %), the antenna, and the solar array angle.",
              "État du satellite",
              "Phase et mode de la mission, soleil ou éclipse, et contact avec une station au sol. Puis les déploiements : chaque panneau solaire (REPLIÉ, EN DÉPLOIEMENT, DÉPLOYÉ avec un %), l'antenne et l'angle des panneaux."),
            Lines(EVENTS, 9, 17,
              "Breakpoints",
              "Key moments found in the recording. Grey ones are done, the highlighted one is next. Push the right stick up/down (or N / P) to jump between them.",
              "Points d'arrêt",
              "Les moments clés de l'enregistrement. Les gris sont passés, celui en surbrillance est le prochain. Poussez le joystick droit vers le haut/bas (ou N / P) pour passer de l'un à l'autre."),

            // ---- 15: done -----------------------------------------------------------------
            S(Shot.Wide, Target.None,
              "You're ready",
              "That's it. Press A (or Right arrow) to return to the main menu, then START. Replay this tour from TUTORIAL on the main menu or in the pause menu's SETTINGS.",
              "C'est parti",
              "C'est tout. Appuyez sur A (ou flèche droite) pour revenir au menu principal, puis DÉMARRER. Refaites cette visite avec TUTORIEL dans le menu principal ou dans PARAMÈTRES du menu pause."),
        };
    }
}
