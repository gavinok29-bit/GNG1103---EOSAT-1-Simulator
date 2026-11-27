using UnityEngine;
using UnityEngine.SceneManagement;

// =====================================================================================
//  AmbientSound — the background hum of space, looping quietly in every scene.
//
//  The sounds and their volumes are in the UI theme (Assets/EOSAT/Resources/UiTheme.asset):
//    ambience       everywhere (the 3D Scifi Kit's Ambiant_Loop)
//    roomAmbience   added in the mission control room (the kit's Computer_loop)
//  Swap the clips there to change them; leave one empty to turn it off.
//  It creates itself and carries on between scenes without restarting; nothing needs setting up.
// =====================================================================================

public class AmbientSound : MonoBehaviour
{
    static AmbientSound instance;
    AudioSource space, room;
    UiTheme theme;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null) return;
        var go = new GameObject("Ambient Sound");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AmbientSound>();
    }

    void Awake()
    {
        theme = UiTheme.Get();
        if (theme == null) { enabled = false; return; }
        space = Loop(theme.ambience, theme.ambienceVolume);
        room = Loop(theme.roomAmbience, theme.roomAmbienceVolume);
        if (space != null) space.Play();
        SceneManager.sceneLoaded += OnScene;
        OnScene(default(Scene), LoadSceneMode.Single);
    }

    void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }

    AudioSource Loop(AudioClip clip, float volume)
    {
        if (clip == null) return null;
        AudioSource s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.volume = volume;
        s.spatialBlend = 0f;          // 2D: the same in both ears wherever you look
        s.playOnAwake = false;
        s.priority = 200;             // lower than clicks and voice messages
        return s;
    }

    // The mission control room's computer hum only plays there.
    void OnScene(Scene s, LoadSceneMode m)
    {
        if (room == null) return;
        if (LaunchSettings.MissionControlMode) { if (!room.isPlaying) room.Play(); }
        else if (room.isPlaying) room.Stop();
    }
}
