using UnityEngine;

namespace RoomOrchestra
{
    /// <summary>Menu > Story (owner, 2026-11-26: "place an option there to play the story mode" on the menu's first row;
    /// the floating Play Story sign is gone): closes the menu and opens story mode. In its own file so the scene keeps a
    /// real reference to it (2026-11-30: kept inside StoryDirector.cs, the scene stored a fragile embedded script and a
    /// test found the button missing).</summary>
    public class StoryMenuButton : MonoBehaviour, IPressable
    {
        public void Press()
        {
            MenuTray.Instance?.SetOpen(false);
            StoryDirector.Instance?.Begin();
        }
    }
}
