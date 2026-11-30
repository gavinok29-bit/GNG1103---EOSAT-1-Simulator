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
              "A quick tour of the simulator. Point at NEXT and pull the trigger (or click it).",
              "Bienvenue",
              "Une courte visite du simulateur. Visez SUIVANT et appuyez sur la gâchette (ou cliquez)."),
            S(Goal.LookAround, false,
              "Look around",
              "Glance left, then right. (Mouse: hold the right button and drag.)",
              "Regardez autour",
              "Regardez à gauche, puis à droite. (Souris : bouton droit + glisser.)"),

            // ---- the spacecraft --------------------------------------------------------------
            S(Goal.Next, true,
              "Meet EOSAT-1",
              "A small Earth-imaging satellite: solar wings for power, an antenna to talk to the ground, a camera underneath.",
              "Voici EOSAT-1",
              "Un petit satellite d'imagerie : panneaux solaires pour l'énergie, antenne pour le sol, caméra en dessous."),
            S(Goal.Next, true,
              "What you're seeing",
              "EOSAT-1 orbits 500 km up, once every ~95 min. The simulator replays its mission in 3D.",
              "Ce que vous voyez",
              "EOSAT-1 orbite à 500 km, un tour toutes les ~95 min. Le simulateur rejoue sa mission en 3D."),

            // ---- starting and stopping ------------------------------------------------------
            S(Goal.Play, true,
              "Start the simulation",
              "Press A (or Space) to play.",
              "Lancez la simulation",
              "Appuyez sur A (ou Espace) pour lancer."),
            S(Goal.PauseThenPlay, true,
              "Pause and play",
              "Press A (or Space) to pause, then again to play.",
              "Pause et lecture",
              "Appuyez sur A (ou Espace) pour la pause, puis encore pour reprendre."),

            // ---- moving the camera ------------------------------------------------------------
            S(Goal.Orbit, true,
              "Fly around",
              "Push the left thumbstick to circle the satellite. (Mouse: right button + drag, or W A S D.)",
              "Tournez autour",
              "Poussez le joystick gauche pour tourner autour. (Souris : bouton droit + glisser, ou W A S D.)"),
            S(Goal.Zoom, true,
              "Zoom",
              "Left grip moves in, right grip moves out. (Mouse wheel, or Q / Z.)",
              "Zoom",
              "Poignée gauche pour approcher, droite pour reculer. (Molette, ou Q / Z.)"),

            // ---- the panels ---------------------------------------------------------------------
            S(Goal.Next, true,
              "The info panels",
              "Live data: position and attitude, events, timing, and the ground track map.",
              "Les panneaux",
              "Données en direct : position et attitude, événements, temps et trace au sol."),
            S(Goal.PanelsOffOn, true,
              "Hide and show the panels",
              "Press X (or I) to hide the panels, then again to show them.",
              "Masquer les panneaux",
              "Appuyez sur X (ou I) pour les masquer, puis encore pour les afficher."),

            // ---- cameras --------------------------------------------------------------------------
            S(Goal.CameraOnboard, true,
              "Switch cameras",
              "Hold B (or E), point at ONBOARD CAMERA and let go.",
              "Changez de caméra",
              "Maintenez B (ou E), visez CAMÉRA DE BORD et relâchez."),
            // ---- the rest -----------------------------------------------------------------------
            S(Goal.Next, true,
              "More controls",
              "Right stick: speed (left / right), events (up / down). Triggers skip 60 s. Menu / Esc: pause menu.",
              "Autres commandes",
              "Joystick droit : vitesse (gauche / droite), événements (haut / bas). Gâchettes : 60 s. Menu / Échap : pause."),
            S(Goal.Finish, true,
              "You're ready",
              "Try anything you like. Then choose START or MAIN MENU.",
              "Vous êtes prêt",
              "Essayez ce que vous voulez. Puis choisissez LANCER ou MENU PRINCIPAL."),
        };
    }
}
