using UnityEngine;

namespace RoomOrchestra
{
    /// <summary>A button on the Echo Battle card: Host, Join, Leave; on a turn Go (start), Again (hear the call again) and Done (end early) (its tap collider is on its visible slab).</summary>
    public class EchoBattleButton : MonoBehaviour
    {
        public enum Kind { Host, Join, Leave, Done, Go, Again }

        [SerializeField] Kind kind;

        public Kind ButtonKind => kind;

        public void Configure(Kind buttonKind) => kind = buttonKind;

        public void Press() => EchoBattleDirector.Instance?.Press(kind);
    }
}
