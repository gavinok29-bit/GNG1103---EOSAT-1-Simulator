using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// =====================================================================================
//  Loc — English / French text for the whole EOSAT-1 VR view.
//
//  Loc.T("key")              -> text in the current language
//  Loc.F("key", a, b)        -> formatted text (numbers use 1,5 in French, 1.5 in English)
//  Loc.State("DEPLOYED")     -> DÉPLOYÉ in French; simulator codes we don't know stay as-is
//  Loc.Toggle()              -> switch language (PlaybackController does this on F / left menu button)
//
//  The choice is remembered between runs. To add a string, add one line to the table.
// =====================================================================================

public static class Loc
{
    public enum Language { English, French }

    public static event System.Action Changed;

    static Language current = Language.English;
    static bool loaded;
    const string PrefKey = "EOSAT_Language";

    public static Language Current
    {
        get { Load(); return current; }
        set
        {
            Load();
            if (current == value) return;
            current = value;
            try { PlayerPrefs.SetInt(PrefKey, (int)value); PlayerPrefs.Save(); } catch { }
            if (Changed != null) Changed();
        }
    }

    public static bool IsFrench { get { return Current == Language.French; } }
    public static void Toggle() { Current = IsFrench ? Language.English : Language.French; }

    static CultureInfo fr, en;
    public static CultureInfo Culture
    {
        get
        {
            if (en == null)
            {
                en = CultureInfo.InvariantCulture;
                try { fr = CultureInfo.GetCultureInfo("fr-CA"); } catch { fr = CultureInfo.InvariantCulture; }
            }
            return IsFrench ? fr : en;
        }
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try { current = (Language)PlayerPrefs.GetInt(PrefKey, 0); } catch { current = Language.English; }
    }

    public static string T(string key)
    {
        string[] pair;
        if (key != null && Table.TryGetValue(key, out pair)) return IsFrench ? pair[1] : pair[0];
        return key;
    }

    public static string F(string key, params object[] args)
    {
        try { return string.Format(Culture, T(key), args); }
        catch (System.FormatException) { return T(key); }
    }

    public static string N(double value, string format) { return value.ToString(format, Culture); }

    /// <summary>Mission elapsed time as T+h:mm:ss.</summary>
    public static string Met(double seconds)
    {
        bool neg = seconds < 0;
        long s = (long)System.Math.Abs(System.Math.Round(seconds));
        return (neg ? "T-" : "T+") + (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    /// <summary>Translate simulator state codes that a reader needs (deployment states etc.).</summary>
    public static string State(string code)
    {
        if (string.IsNullOrEmpty(code)) return "-";
        string[] pair;
        if (Table.TryGetValue("state_" + code, out pair)) return IsFrench ? pair[1] : pair[0];
        return code;
    }

    // key -> { English, French }
    static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
    {
        // ---- connection -------------------------------------------------------------
        { "link",            new[] { "VR link: {0}",                     "Liaison RV : {0}" } },
        { "conn_idle",       new[] { "idle",                             "inactive" } },
        { "conn_connecting", new[] { "connecting to {0}...",             "connexion à {0}..." } },
        { "conn_connected",  new[] { "connected to {0}",                 "connectée à {0}" } },
        { "conn_failed",     new[] { "no connection ({0}), retrying",    "pas de connexion ({0}), nouvel essai" } },
        { "conn_closed",     new[] { "server closed the connection",     "le serveur a fermé la connexion" } },
        { "conn_stopped",    new[] { "stopped",                          "arrêtée" } },
        { "conn_file",       new[] { "playing file {0}",                 "lecture du fichier {0}" } },
        { "frames",          new[] { "frames {0}   bad lines {1}",       "trames {0}   lignes invalides {1}" } },

        // ---- the three panels -------------------------------------------------------
        { "panel_pos",       new[] { "POSITION & ATTITUDE",              "POSITION ET ATTITUDE" } },
        { "panel_events",    new[] { "EVENTS & SATELLITE",               "ÉVÉNEMENTS ET SATELLITE" } },
        { "panel_time",      new[] { "TIMING & PLAYBACK",                "TEMPS ET LECTURE" } },
        { "panel_map",       new[] { "GROUND TRACK",                     "TRACE AU SOL" } },
        { "panel_power",     new[] { "POWER",                            "ÉNERGIE" } },

        // power panel (PowerFeed, POWER DATA setting)
        { "pw_src_live",     new[] { "Channel 2: live power data",       "Canal 2 : données d'énergie en direct" } },
        { "pw_src_file",     new[] { "Channel 2: power data in this recording", "Canal 2 : données d'énergie de l'enregistrement" } },
        { "pw_src_est",      new[] { "ESTIMATE from channel 1 (no channel 2 data)", "ESTIMATION à partir du canal 1 (pas de canal 2)" } },
        { "pw_waiting",      new[] { "connected to {0}, waiting for frames", "connecté à {0}, en attente de trames" } },
        { "pw_no_ch2",       new[] { "no channel 2 at {0}, retrying",   "pas de canal 2 à {0}, nouvel essai" } },
        { "pw_none",         new[] { "No data yet",                      "Pas encore de données" } },
        { "h_pw_now",        new[] { "Now",                              "Maintenant" } },
        { "pw_gen_used",     new[] { "generated {0} W    used {1} W",    "produit {0} W    consommé {1} W" } },
        { "pw_net",          new[] { "net {0} W",                        "bilan {0} W" } },
        { "pw_charging",     new[] { "CHARGING",                         "EN CHARGE" } },
        { "pw_discharging",  new[] { "DISCHARGING",                      "EN DÉCHARGE" } },
        { "h_pw_battery",    new[] { "Battery and bus",                  "Batterie et bus" } },
        { "pw_batt",         new[] { "{0} V   {1} A   {2} °C",            "{0} V   {1} A   {2} °C" } },
        { "pw_bus",          new[] { "bus {0} V",                        "bus {0} V" } },
        { "pw_shed",         new[] { "LOAD SHEDDING stage {0}",          "DÉLESTAGE niveau {0}" } },
        { "pw_shed_none",    new[] { "no load shedding",                 "aucun délestage" } },
        { "pw_strings",      new[] { "solar strings  A {0}   B {1}",     "chaînes solaires  A {0}   B {1}" } },
        { "pw_on",           new[] { "ON",                               "ACTIVE" } },
        { "pw_off",          new[] { "OFF",                              "COUPÉE" } },
        { "pw_batt_na",      new[] { "battery, bus and strings: channel 2 only", "batterie, bus et chaînes : canal 2 seulement" } },
        { "h_pw_sources",    new[] { "Where it comes from",              "Provenance" } },
        { "pw_flaps",        new[] { "flaps   +Y {0} W   -Y {1} W",      "panneaux   +Y {0} W   -Y {1} W" } },
        { "pw_faces",        new[] { "body faces (W)  +X {0}  -X {1}  +Y {2}  -Y {3}  +Z {4}  -Z {5}",
                                     "faces (W)  +X {0}  -X {1}  +Y {2}  -Y {3}  +Z {4}  -Z {5}" } },
        { "pw_graph_hint",   new[] { "6: show the power history graph",  "6 : afficher l'historique de l'énergie" } },
        { "pg_gen",          new[] { "generated",                        "produit" } },
        { "pg_used",         new[] { "used",                             "consommé" } },
        { "pg_soc",          new[] { "battery %",                        "batterie %" } },
        { "pg_eclipse",      new[] { "shaded: eclipse",                  "ombré : éclipse" } },
        { "pg_now",          new[] { "now",                              "maintenant" } },
        { "pg_empty",        new[] { "collecting data...",               "collecte des données..." } },
        { "map_info",        new[] { "LAT {0}   LON {1}   ALT {2} km",   "LAT {0}   LON {1}   ALT {2} km" } },
        { "map_legend",      new[] {
            "<color=#FFFFFF>Spacecraft</color>    <color=#4DA6FF>Ground station</color>    <color=#66FF80>Connected</color>    " +
            "<color=#FFB326>Expected (sunlit)</color>    <color=#4D8CFF>Expected (eclipse)</color>    <color=#8C99AD>Past 90 min</color>    <color=#7A8599>Shaded: night</color>",
            "<color=#FFFFFF>Satellite</color>    <color=#4DA6FF>Station sol</color>    <color=#66FF80>Connectée</color>    " +
            "<color=#FFB326>Prévu (soleil)</color>    <color=#4D8CFF>Prévu (éclipse)</color>    <color=#8C99AD>90 dernières min</color>    <color=#7A8599>Ombré : nuit</color>" } },

        // position / attitude panel
        { "h_orbit",         new[] { "Orbit (ECI frame)",                "Orbite (repère ECI)" } },
        { "h_attitude",      new[] { "Attitude",                         "Attitude" } },
        { "h_directions",    new[] { "Directions (body frame)",          "Directions (repère du satellite)" } },
        { "p_r",             new[] { "r  {0} km",                        "r  {0} km" } },
        { "p_rmag",          new[] { "|r|  {0} km    altitude {1} km",   "|r|  {0} km    altitude {1} km" } },
        { "p_v",             new[] { "v  {0} km/s   |v| {1}",            "v  {0} km/s   |v| {1}" } },
        { "p_latlon",        new[] { "lat {0}°    lon {1}°",             "lat {0}°    lon {1}°" } },
        { "p_q",             new[] { "quaternion q body->ECI [x, y, z, w]", "quaternion q corps->ECI [x ; y ; z ; w]" } },
        { "p_rate",          new[] { "rate {0} °/s   |w| {1}",           "vitesse {0} °/s   |w| {1}" } },
        { "p_aocs",          new[] { "AOCS {0}  pointing {1}",           "SCAO {0}  pointage {1}" } },
        { "p_sun",           new[] { "to Sun    {0}",                    "vers Soleil  {0}" } },
        { "p_earth",         new[] { "to Earth  {0}",                    "vers Terre   {0}" } },
        { "p_gmst",          new[] { "Earth rotation (GMST) {0}°",       "rotation de la Terre (GMST) {0}°" } },

        // events / satellite panel
        { "h_status",        new[] { "Status",                           "État" } },
        { "h_deploy",        new[] { "Deployment",                       "Déploiement" } },
        { "h_breakpoints",   new[] { "Breakpoints",                      "Points d'arrêt" } },
        { "h_eventlog",      new[] { "Event log (live)",                 "Journal des événements (direct)" } },
        { "e_phase",         new[] { "phase {0}    mode {1}",            "phase {0}    mode {1}" } },
        { "e_sun_lit",       new[] { "In sunlight ({0}%)",               "Au soleil ({0} %)" } },
        { "e_no_contact",    new[] { "no ground contact",                "pas de contact sol" } },
        { "e_wing",          new[] { "{0} solar wing  {1}  ({2}%)",      "panneau {0}  {1}  ({2} %)" } },
        { "e_antenna",       new[] { "antenna  {0}  (switch says {1})",  "antenne  {0}  (capteur : {1})" } },
        { "e_in",            new[] { "(in {0} s)",                       "(dans {0} s)" } },
        { "e_none",          new[] { "no events yet",                    "aucun événement" } },

        // timing panel
        { "h_playback",      new[] { "File playback",                    "Lecture du fichier" } },
        { "h_live",          new[] { "Live data",                        "Données en direct" } },
        { "t_speed",         new[] { "speed x{0}",                       "vitesse x{0}" } },
        { "t_met",           new[] { "mission time {0} / {1}",           "temps de mission {0} / {1}" } },
        { "t_met_live",      new[] { "mission time {0}",                 "temps de mission {0}" } },
        { "t_server_speed",  new[] { "simulator speed x{0}",             "vitesse du simulateur x{0}" } },
        { "t_utc",           new[] { "UTC {0}",                          "UTC {0}" } },
        { "t_seq",           new[] { "seq {0}   tick {1}",               "séq {0}   tic {1}" } },

        // ---- intro screen (StartingScreen) -----------------------------------------
        { "menu_title",      new[] { "EOSAT-1 SIMULATOR",                "SIMULATEUR EOSAT-1" } },
        { "menu_subtitle",   new[] { "Mission visualisation  |  GNG 1103", "Visualisation de mission  |  GNG 1103" } },
        { "menu_hint",       new[] { "Left stick: walk   Right stick: turn   Trigger: select",
                                     "Joystick gauche : marcher   Joystick droit : tourner   Gâchette : choisir" } },
        { "menu_start",      new[] { "START",                            "DÉMARRER" } },
        { "menu_loading",    new[] { "LOADING...",                       "CHARGEMENT..." } },
        { "menu_source_live",new[] { "DATA: LIVE  (TCP {0})",            "DONNÉES : EN DIRECT  (TCP {0})" } },
        { "menu_source_file",new[] { "DATA: RECORDED FILE",              "DONNÉES : FICHIER ENREGISTRÉ" } },
        { "menu_source_live_info", new[] { "Live from vr_stub.py or the simulator. Start the server first.",
                                           "En direct de vr_stub.py ou du simulateur. Lancez d'abord le serveur." } },
        { "menu_source_file_info", new[] { "Plays the recorded mission: pause, speed and breakpoints.",
                                           "Rejoue la mission enregistrée : pause, vitesse et points d'arrêt." } },
        { "menu_tutorial",   new[] { "TUTORIAL",                         "TUTORIEL" } },
        { "menu_quit",       new[] { "QUIT",                             "QUITTER" } },
        { "menu_missioncontrol", new[] { "MISSION CONTROL VIEW",         "VUE CENTRE DE CONTRÔLE" } },
        { "menu_language",   new[] { "LANGUAGE: ENGLISH",                "LANGUE : FRANÇAIS" } },
        { "menu_back",       new[] { "BACK",                             "RETOUR" } },
        { "start_title",     new[] { "READY TO START",                   "PRÊT À DÉMARRER" } },
        { "start_file",      new[] { "Press A on the right controller (or Space) to start the simulation.",
                                     "Appuyez sur A sur la manette droite (ou Espace) pour lancer la simulation." } },
        { "start_live",      new[] { "Live data from the mission simulator. Press A (or Space) to begin.",
                                     "Données en direct du simulateur de mission. Appuyez sur A (ou Espace) pour commencer." } },
        { "menu_settings_note", new[] { "Saved for the simulator and the mission control room.",
                                        "Conservés pour le simulateur et le centre de contrôle." } },
        { "tut_title",       new[] { "TUTORIAL",                         "TUTORIEL" } },
        { "tut_body",        new[] {
            "Full tutorial coming soon. Quick reference:\n\n" +
            "Hold B + point the right laser, let go of B  choose a camera\n" +
            "Left stick  orbit around / look up and down;  click = camera home\n" +
            "Left grip / right grip  zoom in / out\n" +
            "Right stick left/right  slower / faster;  up/down = next/previous event\n" +
            "A  pause / play, accept      X  info panels (hold = home)\n" +
            "Y  Sun/Earth lines (hold = velocity arrow)      Triggers  skip -60 s / +60 s; on a panel: move it\n" +
            "Menu button  pause menu (settings, keybinds, back to this screen)",
            "Le tutoriel complet arrive bientôt. Aide-mémoire :\n\n" +
            "Maintenir B + viser avec le laser droit, relâcher B  choisir une caméra\n" +
            "Joystick gauche  tourner autour / regarder en haut et en bas;  clic = position de départ\n" +
            "Poignée gauche / droite  zoom avant / arrière\n" +
            "Joystick droit gauche/droite  plus lent / plus rapide;  haut/bas = événement suiv./préc.\n" +
            "A  pause / lecture, valider      X  panneaux d'info (maintenir = à leur place)\n" +
            "Y  lignes Soleil/Terre (maintenir = flèche de vitesse)      Gâchettes  saut -60 s / +60 s; sur un panneau : le déplacer\n" +
            "Bouton menu  menu pause (paramètres, touches, retour à cet écran)" } },
        { "waiting",         new[] { "waiting for data...",              "en attente de données..." } },

        // ---- pause menu (simulator scene) ---------------------------------------------
        { "pause_title",     new[] { "PAUSED",                           "PAUSE" } },
        { "pause_resume",    new[] { "RESUME",                           "REPRENDRE" } },
        { "pause_settings",  new[] { "SETTINGS",                         "PARAMÈTRES" } },
        { "pause_keybinds",  new[] { "KEYBINDS",                         "TOUCHES" } },
        { "pause_mainmenu",  new[] { "MAIN MENU",                        "MENU PRINCIPAL" } },
        { "pause_note_file", new[] { "The recording is paused",          "L'enregistrement est en pause" } },
        { "pause_note_live", new[] { "Live data keeps running",          "Les données en direct continuent" } },
        { "pause_hint",      new[] { "Trigger / A / click: select     Menu / Esc: back",
                                     "Gâchette / A / clic : choisir     Menu / Échap : retour" } },
        { "pause_tutorial_note", new[] { "Goes back to the platform for the guided tour",
                                         "Retourne à la plateforme pour la visite guidée" } },
        { "pause_show_keyboard", new[] { "SHOW KEYBOARD",                "VOIR LE CLAVIER" } },
        { "pause_show_vr",   new[] { "SHOW VR HEADSET",                  "VOIR LE CASQUE RV" } },
        { "pause_info_std",  new[] { "PANEL INFO: STANDARD",             "INFO DES PANNEAUX : STANDARD" } },
        { "pause_info_adv",  new[] { "PANEL INFO: ADVANCED",             "INFO DES PANNEAUX : AVANCÉE" } },
        { "pause_power_on",  new[] { "POWER DATA: ON",                   "DONNÉES D'ÉNERGIE : ACTIVÉES" } },
        { "pause_power_off", new[] { "POWER DATA: OFF",                  "DONNÉES D'ÉNERGIE : DÉSACTIVÉES" } },

        // ---- mission control room ---------------------------------------------------
        { "mc_title",        new[] { "EOSAT-1 MISSION CONTROL",          "CENTRE DE CONTRÔLE EOSAT-1" } },
        { "mc_enter",        new[] { "ENTER SIMULATION",                 "ENTRER DANS LA SIMULATION" } },
        { "mc_menu",         new[] { "MAIN MENU",                        "MENU PRINCIPAL" } },
        { "mc_window",       new[] { "VIEW FROM ORBIT",                  "VUE DEPUIS L'ORBITE" } },
        { "mc_loading",      new[] { "Starting the simulation...",       "Démarrage de la simulation..." } },
        { "mc_pick",         new[] { "Point at a camera below and pull the trigger (or click) to show it here",
                                     "Visez une caméra ci-dessous et appuyez sur la gâchette (ou cliquez) pour l'afficher ici" } },
        { "mc_hint",         new[] { "Left stick: walk   Right stick: turn   Trigger: press a button   Space: pause",
                                     "Joystick gauche : marcher   Joystick droit : tourner   Gâchette : appuyer   Espace : pause" } },
        { "mc_sat_button",   new[] { "MISSION CONTROL",                  "CENTRE DE CONTRÔLE" } },
        { "mc_play",         new[] { "PLAY",                             "LECTURE" } },
        { "mc_pause",        new[] { "PAUSE",                            "PAUSE" } },
        { "mc_slower",       new[] { "SLOWER",                           "PLUS LENT" } },
        { "mc_faster",       new[] { "FASTER",                           "PLUS VITE" } },
        { "mc_power_title",  new[] { "POWER",                            "ÉNERGIE" } },
        { "mc_power_off",    new[] { "Power data is off.\nSETTINGS > POWER DATA: ON",
                                     "Les données d'énergie sont désactivées.\nPARAMÈTRES > DONNÉES D'ÉNERGIE : ACTIVÉES" } },
        { "mc_graph_show",   new[] { "POWER GRAPH",                      "GRAPHIQUE" } },
        { "mc_graph_hide",   new[] { "HIDE GRAPH",                       "MASQUER" } },

        // ---- cameras (VRViewRig / CameraWheel) -------------------------------------
        { "cam_free",        new[] { "FREE CAMERA",                      "CAMÉRA LIBRE" } },
        { "cam_onboard",     new[] { "ONBOARD CAMERA",                   "CAMÉRA DE BORD" } },
        { "cam_satfixed",    new[] { "SATELLITE FIXED",                  "FIXE SATELLITE" } },
        { "cam_sunfixed",    new[] { "SUN FIXED",                        "FIXE SOLEIL" } },
        { "cam_panelsfixed", new[] { "PANELS FIXED",                     "FIXE PANNEAUX" } },
        { "cam_current",     new[] { "(current)",                        "(actuelle)" } },
        { "cam_wheel_title", new[] { "CAMERA",                           "CAMÉRA" } },
        { "cam_wheel_hint_vr",   new[] { "Point the right controller at a camera, then let go of B (or press A)",
                                         "Visez une caméra avec la manette droite, puis relâchez B (ou appuyez sur A)" } },
        { "cam_wheel_hint_keys", new[] { "Move the mouse, then let go of E",
                                         "Bougez la souris, puis relâchez E" } },

        // ---- controller button labels (ControllerVisuals: look at a controller) ----
        { "ctl_r_a",         new[] { "A  pause / play, accept",          "A  pause / lecture, valider" } },
        { "ctl_r_b",         new[] { "B (hold)  camera wheel",           "B (maintenir)  roue des caméras" } },
        { "ctl_r_stick",     new[] { "Stick  < > speed   ^ v events   press: home",
                                     "Joystick  < > vitesse   ^ v événements   appui : départ" } },
        { "ctl_r_trigger",   new[] { "Trigger  skip +60 s (on a panel: move it)", "Gâchette  avancer de 60 s (sur un panneau : le déplacer)" } },
        { "ctl_r_grip",      new[] { "Grip  zoom out",                   "Poignée  zoom arrière" } },
        { "ctl_l_x",         new[] { "X  info panels (hold: home)",      "X  panneaux d'info (maintenir : place)" } },
        { "ctl_l_y",         new[] { "Y  Sun/Earth lines (hold: velocity)", "Y  lignes Soleil/Terre (maintenir : vitesse)" } },
        { "ctl_l_stick",     new[] { "Stick  orbit / look   press: home", "Joystick  tourner / regarder   appui : départ" } },
        { "ctl_l_menu",      new[] { "Menu  pause menu",                 "Menu  menu pause" } },
        { "ctl_l_trigger",   new[] { "Trigger  skip -60 s (on a panel: move it)", "Gâchette  reculer de 60 s (sur un panneau : le déplacer)" } },
        { "ctl_l_grip",      new[] { "Grip  zoom in",                    "Poignée  zoom avant" } },
        { "mc_settings",     new[] { "SETTINGS",                         "PARAMÈTRES" } },

        // ---- voice control (VoiceControl) ------------------------------------------
        { "pause_voice_on",  new[] { "VOICE: ON",                        "VOIX : ACTIVÉE" } },
        { "pause_voice_off", new[] { "VOICE: OFF",                       "VOIX : DÉSACTIVÉE" } },
        { "pause_voice_na",  new[] { "VOICE: NOT AVAILABLE",             "VOIX : INDISPONIBLE" } },
        { "voice_no_mic",    new[] { "Voice: no microphone heard. Check the headset mic, or set a mic as the Windows default input.",
                                     "Voix : aucun micro détecté. Vérifiez le micro du casque ou choisissez un micro par défaut dans Windows." } },
        { "voice_listening", new[] { "Listening... say a command",       "J'écoute... dites une commande" } },
        { "voice_heard",     new[] { "Voice: {0}",                       "Voix : {0}" } },
        { "voice_help",      new[] { "Say \"{0}\", then: speed up, slow down, skip forward, skip back, pause, play, next event, go to mission control, free / onboard camera, zoom in / out, camera home, show / hide panels, open settings",
                                     "Dites « {0} », puis : plus vite, plus lent, avancer, reculer, pause, lecture, événement suivant, centre de contrôle, caméra libre / de bord, zoom avant / arrière, recentrer, paramètres" } },

        // ---- recordings list (RecordingPicker / RecordingLibrary) -------------------
        { "rec_title",       new[] { "RECORDINGS",                       "ENREGISTREMENTS" } },
        { "rec_hint",        new[] { "Pick the recording RECORDED FILE plays. Live sessions are saved here automatically.",
                                     "Choisissez l'enregistrement à lire. Les sessions en direct sont enregistrées ici automatiquement." } },
        { "rec_builtin",     new[] { "Built-in sample",                  "Exemple intégré" } },
        { "rec_builtin_when",new[] { "built in",                         "intégré" } },
        { "rec_live",        new[] { "Live session",                     "Session en direct" } },
        { "rec_length",      new[] { "{0}, {1} frames",                  "{0}, {1} images" } },
        { "rec_not_scanned", new[] { "not read yet",                     "pas encore lu" } },
        { "rec_no_events",   new[] { "No important events found",        "Aucun événement important" } },
        { "rec_more",        new[] { "+{0} more",                        "+{0} autres" } },
        { "rec_selected",    new[] { "PLAYING",                          "CHOISI" } },
        { "rec_folder",      new[] { "OPEN FOLDER",                      "OUVRIR LE DOSSIER" } },
        { "rec_playing",     new[] { "Recording: {0}  ·  + to change",   "Enregistrement : {0}  ·  + pour changer" } },

        // ---- standard panel info --------------------------------------------------
        { "h_position",      new[] { "Position",                         "Position" } },
        { "s_speed",         new[] { "speed {0} km/s",                   "vitesse {0} km/s" } },
        { "s_rate",          new[] { "turning {0} °/s",                  "rotation {0} °/s" } },
        { "h_arrows",        new[] { "Arrows around the satellite",      "Flèches autour du satellite" } },
        { "lg_sun",          new[] { "Sun",                              "Soleil" } },
        { "lg_earth",        new[] { "Earth",                            "Terre" } },
        { "lg_velocity",     new[] { "velocity",                         "vitesse" } },
        { "lg_station",      new[] { "ground station",                   "station sol" } },
        { "lg_short",        new[] { "short:",                           "courtes :" } },
        { "lg_imager",       new[] { "imager (+Z)",                      "imageur (+Z)" } },
        { "lg_craft",        new[] { "Spacecraft",                       "Satellite" } },
        { "lg_gs",           new[] { "Ground station",                   "Station sol" } },
        { "lg_connected",    new[] { "Connected",                        "Connectée" } },
        { "lg_sunlit",       new[] { "Expected (sunlit)",                "Prévu (soleil)" } },
        { "lg_eclipse",      new[] { "Expected (eclipse)",               "Prévu (éclipse)" } },
        { "lg_past",         new[] { "Past 90 min",                      "90 dernières min" } },
        { "lg_night",        new[] { "Shaded: night",                    "Ombré : nuit" } },
        { "lg_solid",        new[] { "solid",                            "plein" } },
        { "lg_dashed",       new[] { "dashed",                           "pointillé" } },
        { "pause_colour_std",new[] { "COLOURS: STANDARD",                "COULEURS : STANDARD" } },
        { "pause_colour_deut", new[] { "COLOURS: DEUTERANOPE",           "COULEURS : DEUTÉRANOPE" } },
        { "pause_colour_prot", new[] { "COLOURS: PROTANOPE",             "COULEURS : PROTANOPE" } },
        { "pause_colour_trit", new[] { "COLOURS: TRITANOPE",             "COULEURS : TRITANOPE" } },
        { "axis_imager",     new[] { "IMAGER",                           "IMAGEUR" } },

        // ---- readout ---------------------------------------------------------------
        { "phase_line",      new[] { "phase {0}   mode {1}   AOCS {2}/{3}", "phase {0}   mode {1}   SCAO {2}/{3}" } },
        { "pos_line",        new[] { "alt {0} km   lat {1}   lon {2}",   "alt {0} km   lat {1}   lon {2}" } },
        { "eclipse",         new[] { "ECLIPSE",                          "ÉCLIPSE" } },
        { "deploy_line",     new[] { "wings {0} / {1}   antenna {2}",    "panneaux {0} / {1}   antenne {2}" } },
        { "contact",         new[] { "contact: {0}",                     "contact : {0}" } },
        { "rate_line",       new[] { "body rate {0} deg/s",              "vitesse angulaire {0} °/s" } },
        { "tumbling",        new[] { "TUMBLING",                         "CULBUTE" } },
        { "align",           new[] { "imager alignment {0} (1 = nadir)",
                                     "alignement imageur {0} (1 = nadir)" } },

        // ---- playback --------------------------------------------------------------
        { "pb_playing",      new[] { "PLAYING",                          "LECTURE" } },
        { "pb_paused",       new[] { "PAUSED",                           "EN PAUSE" } },
        { "pb_line",         new[] { "{0}  x{1}   {2} / {3}",             "{0}  x{1}   {2} / {3}" } },
        { "pb_ff",           new[] { "(tumble fast-forward x{0})",       "(avance rapide culbute x{0})" } },
        { "pb_next",         new[] { "next: {0} in {1} s",               "prochain : {0} dans {1} s" } },
        { "pb_none",         new[] { "no more events",                   "aucun autre événement" } },
        { "pb_live",         new[] { "LIVE - time is set by the simulator", "EN DIRECT - le temps est géré par le simulateur" } },
        { "toast_event",     new[] { "EVENT: {0}",                       "ÉVÉNEMENT : {0}" } },
        { "toast_jump",      new[] { "Jump to: {0}",                     "Saut vers : {0}" } },
        { "toast_speed",     new[] { "Speed x{0}",                       "Vitesse x{0}" } },
        { "toast_skip_fwd",  new[] { "Skip forward {0} s",               "Avance de {0} s" } },
        { "toast_skip_back", new[] { "Skip back {0} s",                  "Recul de {0} s" } },
        { "toast_paused",    new[] { "Paused",                           "Pause" } },
        { "toast_playing",   new[] { "Playing",                          "Lecture" } },
        { "toast_restart",   new[] { "Restart",                          "Retour au début" } },
        { "toast_no_next",   new[] { "No later event",                   "Aucun événement suivant" } },
        { "toast_no_prev",   new[] { "No earlier event",                 "Aucun événement précédent" } },
        { "toast_lang",      new[] { "English",                          "Français" } },
        { "live_no_control", new[] { "Live data: speed and skips only work when playing a file",
                                     "Données en direct : vitesse et sauts seulement en lecture de fichier" } },
        { "hint_keys",       new[] { "Space pause   - / = speed   Left/Right skip 60 s   P / N previous/next event   F français   E (hold) cameras   L lines   I panel",
                                     "Espace pause   - / = vitesse   Gauche/Droite saut 60 s   P / N événement préc./suiv.   F English   E (maintenir) caméras   L lignes   I panneau" } },

        // ---- tumble warning ------------------------------------------------------
        { "warn_title",      new[] { "TUMBLING DETECTED",                "CULBUTE DÉTECTÉE" } },
        { "warn_jam_title",  new[] { "ANTENNA JAMMED",                   "ANTENNE COINCÉE" } },
        { "warn_jam_sub",    new[] { "The antenna did not deploy fully.\nSee the Events panel.",
                                     "L'antenne ne s'est pas déployée complètement.\nVoir le panneau des événements." } },
        { "warn_blur",       new[] { "View blurred to prevent motion sickness",
                                     "Vue floutée pour éviter le mal des transports" } },
        { "warn_ff",         new[] { "Fast-forwarding x{0}",             "Avance rapide x{0}" } },
        { "warn_live",       new[] { "Live data: waiting for the satellite to stabilise",
                                     "Données en direct : attente de la stabilisation" } },

        // ---- Sun / Earth indicators ----------------------------------------------
        { "sun",             new[] { "SUN",                              "SOLEIL" } },
        { "earth",           new[] { "EARTH",                            "TERRE" } },
        { "alt_km",          new[] { "alt {0} km",                       "alt {0} km" } },
        { "in_eclipse",      new[] { "(in eclipse)",                     "(en éclipse)" } },
        { "station_connected", new[] { "CONNECTED",                      "CONNECTÉ" } },
        { "velocity",        new[] { "VELOCITY",                         "VITESSE" } },

        // ---- mission events (breakpoints) -------------------------------------
        { "ev_start",        new[] { "Start of recording",               "Début de l'enregistrement" } },
        { "ev_phase",        new[] { "Mission phase: {0}",               "Phase de mission : {0}" } },
        { "ev_scmode",       new[] { "Spacecraft mode: {0}",             "Mode du satellite : {0}" } },
        { "ev_aocs",         new[] { "Attitude control mode: {0}",       "Mode SCAO : {0}" } },
        { "ev_target",       new[] { "Imaging target tracking",          "Suivi de cible (imagerie)" } },
        { "ev_antenna_deployed", new[] { "Antenna deployed",             "Antenne déployée" } },
        { "ev_antenna_jammed",   new[] { "Antenna JAMMED",               "Antenne COINCÉE" } },
        { "ev_antenna_state",    new[] { "Antenna: {0}",                 "Antenne : {0}" } },
        { "ev_wing_start",   new[] { "{0} solar wing deploying",         "Déploiement du panneau solaire {0}" } },
        { "ev_wing_done",    new[] { "{0} solar wing deployed",          "Panneau solaire {0} déployé" } },
        { "ev_wing_state",   new[] { "{0} solar wing: {1}",              "Panneau solaire {0} : {1}" } },
        { "ev_ecl_in",       new[] { "Eclipse begins",                   "Début de l'éclipse" } },
        { "ev_ecl_out",      new[] { "Eclipse ends",                     "Fin de l'éclipse" } },
        { "ev_aos",          new[] { "Contact with {0}",                 "Contact avec {0}" } },
        { "ev_los",          new[] { "Contact lost ({0})",               "Fin du contact ({0})" } },
        { "ev_tumble_start", new[] { "Tumbling starts",                  "Début de la culbute" } },
        { "ev_tumble_end",   new[] { "Tumbling stops",                   "Fin de la culbute" } },
        { "ev_loadshed",     new[] { "Load shedding stage {0}",          "Délestage niveau {0}" } },
        { "ev_loadshed_off", new[] { "Load shedding ends",               "Fin du délestage" } },
        { "ev_string_off",   new[] { "Solar string {0} lost",            "Chaîne solaire {0} perdue" } },
        { "ev_string_on",    new[] { "Solar string {0} back",            "Chaîne solaire {0} rétablie" } },

        // ---- simulator state codes shown to the reader ------------------------
        { "state_STOWED",    new[] { "STOWED",                           "REPLIÉ" } },
        { "state_DEPLOYING", new[] { "DEPLOYING",                        "EN DÉPLOIEMENT" } },
        { "state_DEPLOYED",  new[] { "DEPLOYED",                         "DÉPLOYÉ" } },
        { "state_JAMMED",    new[] { "JAMMED",                           "COINCÉ" } },
        { "state_UNKNOWN",   new[] { "UNKNOWN",                          "INCONNU" } },
        // spacecraft / attitude modes: plainer words for the panels and event list
        { "state_NOMINAL",   new[] { "NORMAL",                           "NORMAL" } },
    };
}
