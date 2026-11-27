using System.Collections.Generic;

// =====================================================================================
//  TutorialSteps — THE TEXT OF THE GUIDED TOUR. Edit this file to change what it says.
//
//  Each step is one caption on the card under the big screen on the platform:
//
//      S(Goal.Next, true,                     <- what moves it on, and whether it needs the simulation
//        "Title in English",
//        "Body text in English",
//        "Titre en français",
//        "Texte en français"),
//
//  * Change the four strings to change what a step says. Keep the quotes and the comma at the end.
//  * Delete a whole step (from "S(" to its closing "),") to remove it; copy one to add one.
//  * The step counter ("Step 3 / 14") updates by itself.
//
//  What moves a step on (the tour doesn't go on until it's done):
//    Goal.Next            a reading step: point at NEXT and pull the trigger (or click it)
//    Goal.LookAround      turn your head left and right (desktop: right mouse + drag)
//    Goal.Play            start the simulation (A / Space); it's paused at the start of this step
//    Goal.PauseThenPlay   pause it, then play it again (A / Space)
//    Goal.Orbit           fly round the satellite (left stick / right mouse + drag / W A S D)
//    Goal.Zoom            zoom in or out (grips / mouse wheel / Q Z)
//    Goal.PanelsOffOn     hide the info panels and show them again (X / I)
//    Goal.CameraOnboard   choose ONBOARD CAMERA on the camera wheel (hold B / E)
//    Goal.CameraFree      choose FREE CAMERA on the camera wheel
//    Goal.Finish          the last step: free practice, then ENTER SIMULATION or MAIN MENU
//  The second value: false = on the platform only, true = uses the simulation on the screen
//  (the first true step waits for it to load).
// =====================================================================================

public partial class TutorialController
{
    static List<Step> BuildSteps()
    {
        return new List<Step>
        {
            // ---- on the platform ----------------------------------------------------------
            S(Goal.Next, false,
              "Welcome",
              "This short tour teaches you the simulator right here on the platform. Point your right controller at NEXT and pull the trigger (with a mouse, click it).",
              "Bienvenue",
              "Cette courte visite vous apprend le simulateur ici même, sur la plateforme. Pointez la manette droite vers SUIVANT et appuyez sur la gâchette (à la souris, cliquez dessus)."),
            S(Goal.LookAround, false,
              "Look around",
              "Turn your head a little to look around the platform: glance left, then right. (Without a headset: hold the right mouse button and drag.)",
              "Regardez autour de vous",
              "Tournez la tête pour regarder la plateforme : regardez à gauche, puis à droite. (Sans casque : maintenez le bouton droit de la souris et glissez.)"),

            // ---- the spacecraft --------------------------------------------------------------
            S(Goal.Next, true,
              "Meet EOSAT-1",
              "On the screen is EOSAT-1, a small Earth-imaging satellite. Its two solar wings make its power, its radio antenna talks to ground stations, and the camera on its bottom face photographs the Earth.",
              "Voici EOSAT-1",
              "À l'écran : EOSAT-1, un petit satellite d'imagerie de la Terre. Ses deux panneaux solaires produisent son énergie, son antenne radio communique avec les stations au sol, et la caméra sur sa face du dessous photographie la Terre."),
            S(Goal.Next, true,
              "What the simulator shows",
              "EOSAT-1 flies about 500 km up and circles the Earth every 95 minutes or so. The simulator replays its mission in 3D: where it is, which way it faces, its sunlight and its key events.",
              "Ce que montre le simulateur",
              "EOSAT-1 vole à environ 500 km d'altitude et fait le tour de la Terre en 95 minutes environ. Le simulateur rejoue sa mission en 3D : où il est, vers où il pointe, son ensoleillement et ses événements clés."),

            // ---- starting and stopping ------------------------------------------------------
            S(Goal.Play, true,
              "Start the simulation",
              "The simulation is paused. Press A on your right controller (or Space) to start it.",
              "Lancez la simulation",
              "La simulation est en pause. Appuyez sur A sur la manette droite (ou Espace) pour la lancer."),
            S(Goal.PauseThenPlay, true,
              "Stop and start",
              "Press A (or Space) to pause it, then press it again to play. Pausing never loses your place.",
              "Arrêter et reprendre",
              "Appuyez sur A (ou Espace) pour la mettre en pause, puis encore pour la reprendre. La pause ne vous fait jamais perdre votre place."),

            // ---- moving the camera ------------------------------------------------------------
            S(Goal.Orbit, true,
              "Fly around the satellite",
              "Push the left thumbstick to circle the satellite and see it from every side. (Mouse: hold the right button and drag, or W A S D.)",
              "Tournez autour du satellite",
              "Poussez le joystick gauche pour tourner autour du satellite et le voir sous tous les angles. (Souris : maintenez le bouton droit et glissez, ou W A S D.)"),
            S(Goal.Zoom, true,
              "Zoom",
              "Squeeze the left grip to move in, and the right grip to move out. (Mouse wheel, or Q / Z.)",
              "Zoom",
              "Serrez la poignée gauche pour vous rapprocher et la poignée droite pour vous éloigner. (Molette, ou Q / Z.)"),

            // ---- the panels ---------------------------------------------------------------------
            S(Goal.Next, true,
              "The info panels",
              "The floating panels show live data: POSITION & ATTITUDE (where it is, which way it points), EVENTS & SATELLITE (mission phase, sunlight, deployments), TIMING (speed, mission clock, next event) and GROUND TRACK (its path over a world map).",
              "Les panneaux d'information",
              "Les panneaux flottants montrent les données en direct : POSITION ET ATTITUDE (où il est, vers où il pointe), ÉVÉNEMENTS ET SATELLITE (phase, soleil, déploiements), TEMPS (vitesse, horloge, prochain événement) et TRACE AU SOL (son trajet sur une carte)."),
            S(Goal.PanelsOffOn, true,
              "Hide and show the panels",
              "Press X on your left controller (or I) to hide the panels, then press it again to bring them back.",
              "Masquer et afficher les panneaux",
              "Appuyez sur X sur la manette gauche (ou I) pour masquer les panneaux, puis encore pour les faire revenir."),

            // ---- cameras --------------------------------------------------------------------------
            S(Goal.CameraOnboard, true,
              "Switch cameras",
              "There are five cameras. Hold B on your right controller (or E) to open the camera wheel, point at ONBOARD CAMERA and let go. It's the view through the satellite's own camera; the tour brings you back to the free camera after.",
              "Changez de caméra",
              "Il y a cinq caméras. Maintenez B sur la manette droite (ou E) pour ouvrir la roue, visez CAMÉRA DE BORD et relâchez. C'est la vue par la caméra du satellite."),
            // ---- the rest -----------------------------------------------------------------------
            S(Goal.Next, true,
              "A few more controls",
              "Right thumbstick: flick left / right to change speed, up / down to jump between key events. The triggers skip 60 s. The menu button (or Esc) opens the pause menu: settings and the full controls list.",
              "Quelques commandes de plus",
              "Joystick droit : à gauche / droite pour la vitesse, en haut / bas pour passer d'un événement clé à l'autre. Les gâchettes sautent 60 s. Le bouton menu (ou Échap) ouvre le menu pause : réglages et liste complète des commandes."),
            S(Goal.Finish, true,
              "You're ready",
              "Try anything you like on the screen. When you're ready, point at ENTER SIMULATION to go into the real simulation, or MAIN MENU to go back.",
              "Vous êtes prêt",
              "Essayez ce que vous voulez à l'écran. Quand vous êtes prêt, visez ENTRER DANS LA SIMULATION pour passer à la vraie simulation, ou MENU PRINCIPAL pour revenir."),
        };
    }
}
