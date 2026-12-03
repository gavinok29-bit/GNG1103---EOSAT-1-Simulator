using UnityEngine;

/// <summary>
/// Marks a collider as a menu panel: MenuPointer's laser stops on it (even if a wall is nearer,
/// since the panel is drawn on top) and buttons behind it can't be pointed at through it.
/// PauseMenu puts one on each page's card.
/// </summary>
public class MenuBlocker : MonoBehaviour { }
