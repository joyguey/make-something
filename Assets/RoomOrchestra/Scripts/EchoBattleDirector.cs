using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RoomOrchestra
{
    /// <summary>
    /// The Echo Battle (easter egg, a Version 3 nice-to-have; owner 2026-10-30): two headsets on the same Wi-Fi take turns.
    /// One calls a phrase of up to 4 notes in one bar; the other hears it played on their own furniture and echoes it in the
    /// next bar; exact notes score 2, one 16th off 1 (<see cref="EchoBattleRules"/>). Unlock: pick Flutter, Bop, Boom,
    /// Flutter, Bop, Boom within 6 s (<see cref="SecretUnlock"/>); the same again hides it. A card beside the leaf has Host,
    /// Join and Leave (Leave also puts the card away), a status line (with a 3-2-1-GO count) and the score. Each headset judges its own player against its
    /// own beat (the music clock), so Wi-Fi delay never decides a point; only notes and scores travel (<see cref="EchoBattleLink"/>).
    /// During a battle notes are one-shots: they sound and are taken straight back out of the song, so nothing loops. The
    /// battle is a separate mode that never takes over normal play (owner): the player's own song is set aside (kept,
    /// silent) while a battle runs and plays on as before when they leave it.
    /// Taps, the controller and thrown balls all play notes, as everywhere else.
    /// Since 2026-11-22 (owner: "an easier way to access than the easter egg") Menu > Play together brings the card
    /// out too. With nobody found after <see cref="StillLookingSeconds"/> the card says what to check.
    /// </summary>
    public class EchoBattleDirector : MonoBehaviour
    {
        public const float ParkedScale = 0.08f, ResultSeconds = 1.5f; // of the card's 1.5x size: 12% of the original, so it still fits the cloud and its thinnest drip stays above 1 mm
        /// <summary>The other player's call starts at a bar at least this far ahead (s), so no note is scheduled in the past.</summary>
        public const float ListenLead = 0.4f;
        /// <summary>How loud the other player's call plays from the card itself (it also sounds on the furniture, softer).</summary>
        public const float HeardOnCard = 0.9f, HeardOnFurniture = 0.5f;
        /// <summary>After this long without the other headset, the card says what to check.</summary>
        public const float StillLookingSeconds = 20f;

        public enum Phase { Hidden, Menu, Pairing, CountIn, Recording, WaitingForThem, Listening, Between, Over, Setup }

        [SerializeField] Transform card;
        [SerializeField] Vector3 cardHome, cardScale = Vector3.one;
        [SerializeField] Transform park;
        [SerializeField] TMP_Text status, score;
        [SerializeField] EchoConductor conductor;
        [Tooltip("The street-style title tag, English then Chinese; the one not in use waits behind the card's wall.")]
        [SerializeField] Transform[] titles;
        [SerializeField] Vector3 titleShown;

        readonly SecretUnlock m_Unlock = new();
        readonly List<PhraseNote> m_Recorded = new();
        OrbType m_LastOrb;
        bool m_HaveOrb;
        EchoBattleLink m_Link;
        EchoBattleMatch m_Match;
        long m_CountBar = -1, m_ListenBar = -1;
        bool m_Echoing;
        float m_NextTurnAt = -1f;
        int m_LastBeatShown = -1;
        AndroidMulticast m_Multicast;
        // Test hooks: two ends on one machine use their own ports and loopback (EchoBattleLink).
        int m_LocalPort = EchoBattleLink.DefaultPort, m_PeerPort = EchoBattleLink.DefaultPort;
        System.Net.IPAddress m_Broadcast;
        // The host's instruments, chosen and locked in when HOST is pressed; the joining player puts the same ones on
        // their furniture, and only then does play start (owner, 2026-11-16).
        List<InstrumentType> m_Set = new();
        InstrumentType[] m_OwnPlaces; // the joining player's own arrangement, put back when the battle ends
        bool m_Hosting, m_ReadySent;
        float m_SayAgainAt = -1f;
        float m_PairingSince;
        bool m_StillLookingSaid;
        // a turn: when its bars started, the words at its top, what the counter last showed
        long m_ListenEnd = -1;
        double m_RecordStartDsp, m_RecordEndDsp;
        string m_Headline;
        int m_LeftShown = -1, m_SecondsShown = -1;
        List<PhraseNote> m_Heard = new();
        int m_HeardShown = -1;
        AudioSource[] m_CardVoices;
        int m_NextCardVoice;
        float m_PulseUntil = -1f;
        const float PulseSeconds = 1.2f;
        // HOST or JOIN pressed while the opening or the instrument placing is still going: the battle opens once it's done
        EchoBattleLink.Role? m_PendingRole;
        float m_PendingSince;
        /// <summary>The longest a HOST or JOIN press waits for the room to be set up (s), so it can never be stuck.</summary>
        public const float SetupWaitSeconds = 120f;

        /// <summary>The opening is playing or the instruments are still being placed in the room. A battle started then
        /// had no instruments to play and its sounds were taken away with the virtual room (headset with a stand-in
        /// second headset, 2026-12-05: "Play together" on the title began the battle during the opening).</summary>
        public static bool SetupBusy
        {
            get
            {
                if (IntroSequence.Instance != null && IntroSequence.Instance.Playing) return true;
                var furniture = RealFurniture.Instance;
                var walls = RealWalls.Instance;
                return furniture != null && walls != null && walls.CanScan && furniture.State != RealFurniture.Phase.Placed;
            }
        }

        /// <summary>The instruments this battle is played on (the host's).</summary>
        public IReadOnlyList<InstrumentType> Instruments => m_Set;

        public static EchoBattleDirector Instance { get; private set; }
        public Phase State { get; private set; } = Phase.Hidden;
        public EchoBattleMatch Match => m_Match;
        public string StatusText => status != null ? status.text : "";
        public bool Shown => State != Phase.Hidden;
        public Transform Card => card;

        public void Configure(Transform battleCard, Transform parkPoint, TMP_Text statusText, TMP_Text scoreText, EchoConductor echoes)
        {
            card = battleCard;
            park = parkPoint;
            status = statusText;
            score = scoreText;
            conductor = echoes;
            cardHome = card.localPosition;
            cardScale = card.localScale;
        }

        public void ConfigureTitles(Transform[] titleWords)
        {
            titles = titleWords;
            if (titles.Length > 0) titleShown = titles[0].localPosition;
            ShowTitle(UiLanguage.English);
        }

        /// <summary>The title tag in the language in use (the other one sits behind the card's brick wall).</summary>
        public Transform ShownTitle { get; private set; }

        void ShowTitle(UiLanguage language)
        {
            if (titles == null || titles.Length == 0) return;
            int want = language == UiLanguage.Chinese && titles.Length > 1 ? 1 : 0;
            for (int i = 0; i < titles.Length; i++)
                titles[i].localPosition = i == want ? titleShown : titleShown + new Vector3(0f, 0f, 0.12f); // behind the wall
            ShownTitle = titles[want];
        }

        public void UseTestNetwork(int localPort, int peerPort)
        {
            m_LocalPort = localPort;
            m_PeerPort = peerPort;
            m_Broadcast = System.Net.IPAddress.Loopback;
        }

        void OnEnable()
        {
            Instance = this;
            Localization.Changed += ShowTitle;
            EchoConductor.NoteAdded += OnNoteAdded;
            MusicalHitPipeline.Committed += OnHit;
            InstrumentPacks.RefusedWhileLocked += OnLockedPress;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            Localization.Changed -= ShowTitle;
            EchoConductor.NoteAdded -= OnNoteAdded;
            MusicalHitPipeline.Committed -= OnHit;
            InstrumentPacks.RefusedWhileLocked -= OnLockedPress;
            CloseLink();
        }

        bool InBattle => State != Phase.Hidden && State != Phase.Menu && State != Phase.Over;

        // HOST and JOIN show only where they do something (the card's menu, and after a battle); while pairing or
        // playing, LEAVE is the only button, so there is nothing to press by mistake.
        Phase m_ButtonsFor = (Phase)(-1);

        void ShowButtonsFor(Phase state)
        {
            if (state == m_ButtonsFor || card == null) return;
            m_ButtonsFor = state;
            bool choosing = state == Phase.Menu || state == Phase.Over;
            foreach (var button in card.GetComponentsInChildren<EchoBattleButton>(true))
            {
                if (button.ButtonKind == EchoBattleButton.Kind.Leave) continue;
                bool show = button.ButtonKind switch
                {
                    EchoBattleButton.Kind.Done => state == Phase.Recording, // during your turn
                    EchoBattleButton.Kind.Go => state == Phase.CountIn,     // your turn, when you're ready
                    EchoBattleButton.Kind.Again => state == Phase.CountIn && m_Echoing,
                    _ => choosing
                };
                if (button.gameObject.activeSelf != show) button.gameObject.SetActive(show);
            }
        }

        void Update()
        {
            WatchForTheSecret();
            ShowButtonsFor(State);
            if (State == Phase.Hidden)
            {
                if (park != null && card != null && card.position != park.position) Park();
                return;
            }
            if (m_Link != null)
            {
                foreach (var message in m_Link.Poll(Time.time)) Handle(message);
                if (m_Link != null && m_Link.Status.StartsWith("The other headset")) Lost();
            }
            OpenIfSetUp();
            Tick();
            Pulse();
        }

        // Your turn: the card swells a little and settles, so it's noticed in the middle of play (owner, 2026-12-05:
        // "it gets lost in the chaos of the game"); it never moves toward the player. Reduced motion: still.
        void Pulse()
        {
            if (card == null || State == Phase.Hidden) return;
            float left = m_PulseUntil - Time.time;
            if (left <= 0f || CharacterFace.ReducedMotion) { if (card.localScale != cardScale) card.localScale = cardScale; return; }
            float t = 1f - left / PulseSeconds;
            card.localScale = cardScale * (1f + 0.08f * Mathf.Sin(t * Mathf.PI * 3f) * (1f - t));
        }

        // ---- The easter egg ----
        void WatchForTheSecret()
        {
            var selector = OrbSelector.Instance;
            if (selector == null) return;
            var orb = selector.SelectedOrb;
            if (m_HaveOrb && orb == m_LastOrb) return;
            bool first = !m_HaveOrb;
            m_HaveOrb = true;
            m_LastOrb = orb;
            if (first || !m_Unlock.Selected(orb, Time.time)) return;
            // The secret only ever brings the card out (repeating it must not put away what it just showed); Leave closes it.
            if (State != Phase.Hidden) return;
            if (TutorialDirector.Instance != null && TutorialDirector.Instance.Active)
            {
                Debug.Log("[RoomOrchestra] Echo Battle: found, but the lesson is on (finish or skip it first)");
                return;
            }
            Show();
        }

        /// <summary>Menu, Play together: the card, saying how to play (two headsets on one Wi-Fi). Already out: it stays as it is.</summary>
        public void ShowFromMenu()
        {
            TutorialDirector.Instance?.Dismiss(); // Flutter's bubble never covers the card (owner, 2026-11-22)
            if (State != Phase.Hidden)
            {
                if (card != null) PoofCloud.PoofAt(card.position, 2.5f); // here it is
                return;
            }
            Show();
            Say(UiTerm.BattleIntro);
            Debug.Log("[RoomOrchestra] Echo Battle: opened from the menu");
        }

        /// <summary>Render queues that draw the card before the real room's occluders (Geometry-20 and -10), so real
        /// furniture never hides it (owner, 2026-12-05: "certain furniture started to occlude the echo battle card").</summary>
        public const int CardQueue = 1960, CardTextQueue = 1965;
        bool m_OnTop;

        void KeepInFrontOfTheRoom()
        {
            if (m_OnTop || card == null) return;
            m_OnTop = true;
            foreach (var r in card.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<TMP_Text>() != null) continue;
                foreach (var m in r.materials) m.renderQueue = CardQueue; // its own copies: the shared ones are left alone
            }
            foreach (var t in card.GetComponentsInChildren<TMP_Text>(true)) t.fontMaterial.renderQueue = CardTextQueue;
        }

        /// <summary>Where the card goes when a battle opens: toward the player's instruments (owner, 2026-12-05: "where
        /// the furniture is placed the most"), a little above the eyes, and always nearer than any real wall or furniture
        /// that way, so the pointer reaches its buttons (a card behind a real wall could be seen but not pressed).</summary>
        public const float CardDistance = 1.2f, CardAboveEyes = 0.15f, CardNearest = 0.7f;

        void PlaceTowardTheInstruments()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null || card == null) return;
            var dir = head.forward;
            var active = InstrumentTarget.Active;
            if (active.Count > 0)
            {
                var middle = Vector3.zero;
                foreach (var t in active) middle += t.transform.position;
                middle /= active.Count;
                var d = middle - head.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.04f) dir = d;
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            var from = head.position;
            var at = from + dir * CardDistance + Vector3.up * CardAboveEyes;
            var ray = at - from;
            float nearest = ray.magnitude + 0.3f;
            foreach (var hit in Physics.RaycastAll(from, ray.normalized, nearest, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(card) && hit.distance < nearest) nearest = hit.distance;
            if (nearest < ray.magnitude + 0.25f) at = from + ray.normalized * Mathf.Max(CardNearest, nearest - 0.25f);
            card.position = at;
            card.rotation = Quaternion.LookRotation(dir, Vector3.up); // its face (-Z) toward the player
            Debug.Log($"[RoomOrchestra] Echo Battle: card toward the instruments, {Vector3.Distance(from, at):F2} m away");
        }

        public void Show()
        {
            KeepInFrontOfTheRoom();
            ShowTitle(Localization.Current);
            State = Phase.Menu;
            if (card != null)
            {
                card.localPosition = cardHome;
                card.localScale = cardScale;
                PlaceTowardTheInstruments();
                foreach (var c in card.GetComponentsInChildren<Collider>(true)) c.enabled = true;
            }
            Say(UiTerm.BattleFound);
            SetScore("");
            if (card != null) PoofCloud.PoofAt(card.position, 2.5f); // it arrives in a poof, so it's noticed
            Debug.Log("[RoomOrchestra] Echo Battle: unlocked (the secret: Flutter, Bop, Boom, twice)");
        }

        public void Hide()
        {
            Leave(sendBye: true);
            State = Phase.Hidden;
            Park();
            Debug.Log("[RoomOrchestra] Echo Battle: hidden");
        }

        void Park()
        {
            if (card == null || park == null) return;
            card.position = park.position;
            card.localScale = cardScale * ParkedScale;
            foreach (var c in card.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }

        // ---- Buttons ----
        public void Press(EchoBattleButton.Kind kind)
        {
            switch (kind)
            {
                // HOST and JOIN only start something from the card's menu. Pressed again while pairing or in a battle they
                // do nothing (V4 feedback: "my coop partner ended up leaving the game by accidentally pressing join twice":
                // a second press reopened the link, which said goodbye to the other headset). Only LEAVE leaves.
                case EchoBattleButton.Kind.Host:
                    if (State == Phase.Menu || State == Phase.Over) OpenWhenReady(EchoBattleLink.Role.Host);
                    break;
                case EchoBattleButton.Kind.Join:
                    if (State == Phase.Menu || State == Phase.Over) OpenWhenReady(EchoBattleLink.Role.Guest);
                    break;
                case EchoBattleButton.Kind.Go: // the player is ready: the turn begins
                    if (State == Phase.CountIn) StartRecording();
                    break;
                case EchoBattleButton.Kind.Again: // hear the other player's call again before echoing
                    if (State == Phase.CountIn && m_Echoing && m_Heard.Count > 0)
                    {
                        PlayHeard(m_Heard);
                        m_HeardShown = -1;
                        Debug.Log("[RoomOrchestra] Echo Battle: AGAIN");
                    }
                    break;
                case EchoBattleButton.Kind.Done: // the turn ends now (owner, 2026-12-05: "an end turn button")
                    if (State == Phase.Recording) { Debug.Log("[RoomOrchestra] Echo Battle: DONE pressed"); EndRecording(); }
                    break;
                case EchoBattleButton.Kind.Leave:
                    m_PendingRole = null;
                    if (State == Phase.Menu || State == Phase.Over)
                    {
                        Hide(); // not in a battle: put the card away
                        break;
                    }
                    Leave(sendBye: true);
                    State = Phase.Menu;
                    Say(UiTerm.BattleFound);
                    SetScore("");
                    break;
            }
        }

        void OpenWhenReady(EchoBattleLink.Role role)
        {
            if (!SetupBusy) { m_PendingRole = null; Open(role); return; }
            m_PendingRole = role;
            m_PendingSince = Time.time;
            Say(UiTerm.BattlePlaceFirst);
            Debug.Log($"[RoomOrchestra] Echo Battle: {role} waits until the instruments are placed");
        }

        void OpenIfSetUp()
        {
            if (m_PendingRole == null || (State != Phase.Menu && State != Phase.Over)) return;
            bool waitedTooLong = Time.time - m_PendingSince >= SetupWaitSeconds;
            if (SetupBusy && !waitedTooLong) return;
            var role = m_PendingRole.Value;
            m_PendingRole = null;
            Debug.Log($"[RoomOrchestra] Echo Battle: the room is set up{(waitedTooLong ? " (or waited long enough)" : "")}; {role} now");
            Open(role);
        }

        void Open(EchoBattleLink.Role role)
        {
            Leave(sendBye: true);
            conductor?.SetSongMuted(true); // the player's own song waits, kept and silent
            m_Multicast = AndroidMulticast.Acquire();
            m_Link = new EchoBattleLink(role, m_LocalPort, m_PeerPort, m_Broadcast);
            try { m_Link.Open(); }
            catch (System.Net.Sockets.SocketException e)
            {
                Debug.LogWarning($"[RoomOrchestra] Echo Battle: couldn't open the network ({e.SocketErrorCode})");
                CloseLink();
                conductor?.SetSongMuted(false);
                Say(UiTerm.BattleGone);
                return;
            }
            PlaceTowardTheInstruments(); // the instruments are placed by now
            State = Phase.Pairing;
            m_PairingSince = Time.time;
            m_StillLookingSaid = false;
            m_Hosting = role == EchoBattleLink.Role.Host;
            m_ReadySent = false;
            m_Set = new List<InstrumentType>();
            if (m_Hosting)
            {
                // the host's instruments, as they are on the furniture now, are the battle's: locked in from here
                // left to right as the furniture stands (table, chair, lamp), as the card lists them
                var places = InstrumentPacks.Instance != null ? InstrumentPacks.Instance.Places() : null;
                if (places != null) foreach (var type in places) if (!m_Set.Contains(type)) m_Set.Add(type);
                foreach (var target in InstrumentTarget.Active) if (!m_Set.Contains(target.Instrument)) m_Set.Add(target.Instrument);
                InstrumentPacks.Locked = true;
                Say(UiTerm.BattleWaiting, SetNames());
                SetScore(string.Format(UiText.Get(UiTerm.BattleHostSet, Localization.Current), SetNames()));
            }
            else Say(UiTerm.BattleLooking);
            Debug.Log($"[RoomOrchestra] Echo Battle: {(role == EchoBattleLink.Role.Host ? "hosting" : "looking for a host")}");
        }

        void Leave(bool sendBye)
        {
            if (m_Link != null && sendBye && m_Link.Connected)
            {
                m_Link.Send("BYE");
                m_Link.Poll(Time.time); // one try; the other side also notices silence
            }
            CloseLink();
            m_Match = null;
            m_CountBar = m_ListenBar = -1;
            m_NextTurnAt = -1f;
            ReleaseInstruments();
            conductor?.SetSongMuted(false); // back to the player's own song
        }

        // The battle no longer holds the instruments; the joining player's own arrangement goes back on their furniture.
        void ReleaseInstruments()
        {
            InstrumentPacks.Locked = false;
            InstrumentPacks.Wanted = null;
            if (m_OwnPlaces != null) InstrumentPacks.Instance?.SetPlaces(m_OwnPlaces, remember: false); // the saved ones were never replaced
            m_OwnPlaces = null;
            m_ReadySent = false;
        }

        string SetNames() => UiText.Names(m_Set, Localization.Current);

        // Change pressed while the instruments are locked in: the card says why, then goes back to what it was saying.
        string m_SaidBefore, m_LastNeed;

        void OnLockedPress()
        {
            if (!InBattle || status == null) return;
            if (m_SayAgainAt < 0f) m_SaidBefore = status.text;
            Say(UiTerm.BattleLocked);
            m_SayAgainAt = Time.time + 2.5f;
        }

        // The joining player's room against the host's set: what is still missing, and READY once nothing is.
        void MatchTheHost()
        {
            if (m_Hosting || m_ReadySent) return;
            var here = new HashSet<InstrumentType>();
            foreach (var target in InstrumentTarget.Active) here.Add(target.Instrument);
            var missing = EchoBattleRules.Missing(m_Set, here, InstrumentTarget.Active.Count);
            SetScore(string.Format(UiText.Get(UiTerm.BattleHostSet, Localization.Current), SetNames()));
            if (missing.Count > 0)
            {
                string need = UiText.Names(missing, Localization.Current);
                if (need != m_LastNeed) Say(UiTerm.BattleNeed, need);
                m_LastNeed = need;
                return;
            }
            InstrumentPacks.Wanted = null;
            InstrumentPacks.Locked = true;
            m_ReadySent = true;
            m_Link?.Send("READY");
            Say(UiTerm.BattlePlaced);
            Debug.Log("[RoomOrchestra] Echo Battle: this room has the host's instruments; ready");
        }

        void CloseLink()
        {
            m_Link?.Dispose();
            m_Link = null;
            m_Multicast?.Release();
            m_Multicast = null;
        }

        void Lost()
        {
            Leave(sendBye: false);
            State = Phase.Menu;
            Say(UiTerm.BattleGone);
            Debug.Log("[RoomOrchestra] Echo Battle: the other headset stopped answering");
        }

        // ---- Messages ----
        void Handle(EchoBattleLink.Message message)
        {
            Debug.Log($"[RoomOrchestra] Echo Battle: got {message}");
            switch (message.Type)
            {
                case "JOIN": // we host: the guest is in, and is told which instruments this battle is played on
                    if (!m_Hosting || State != Phase.Pairing) return;
                    m_Link.Send("SET", EchoBattleRules.EncodeSet(m_Set));
                    State = Phase.Setup;
                    Say(UiTerm.BattleTheyPlace, SetNames());
                    break;
                case "SET": // we joined: put the host's instruments on this room's furniture
                    if (m_Hosting || State != Phase.Pairing || !EchoBattleRules.TryDecodeSet(message.Payload, out var set)) return;
                    m_Set = set;
                    m_OwnPlaces = InstrumentPacks.Instance != null ? InstrumentPacks.Instance.Places() : null;
                    // automatic (owner, 2026-11-22): the host's instruments go straight onto this room's furniture, not
                    // remembered, so the player's own come back after the battle; Change still works if one didn't fit
                    if (m_OwnPlaces != null) InstrumentPacks.Instance.SetPlaces(EchoBattleRules.MatchPlaces(m_Set, m_OwnPlaces), remember: false);
                    InstrumentPacks.Wanted = m_Set;
                    m_LastNeed = null;
                    State = Phase.Setup;
                    Debug.Log($"[RoomOrchestra] Echo Battle: the host plays {string.Join(", ", m_Set)}");
                    MatchTheHost();
                    break;
                case "READY": // we host: their room matches; we call first
                    if (!m_Hosting || State != Phase.Setup) return;
                    m_Link.Send("START");
                    StartMatch(isHost: true);
                    break;
                case "START":
                    if (m_Hosting || !m_ReadySent || m_Match != null) return;
                    StartMatch(isHost: false);
                    break;
                case "CALL":
                    var parts = message.Payload.Split('|');
                    if (m_Match == null || parts.Length < 2 || !EchoBattleRules.TryDecode(parts[1], out var phrase)) return;
                    m_Match.Heard(phrase);
                    Listen(phrase);
                    break;
                case "SCORE":
                    var s = message.Payload.Split('|');
                    if (m_Match == null || s.Length < 2 || !int.TryParse(s[1], out int points)) return;
                    m_Match.TheyScored(points);
                    Say(UiTerm.BattleGotPoints, points);
                    ShowScore();
                    NextTurnSoon();
                    break;
                case "BYE":
                    Lost();
                    break;
            }
        }

        void StartMatch(bool isHost)
        {
            m_Match = new EchoBattleMatch(isHost);
            Debug.Log($"[RoomOrchestra] Echo Battle: match on, {(isHost ? "we" : "they")} call first");
            BeginTurn();
        }

        // ---- Turns, on the music clock ----
        long Bar => conductor != null && conductor.Clock != null ? conductor.Clock.BarIndex(AudioSettings.dspTime) : 0;

        void BeginTurn()
        {
            m_NextTurnAt = -1f;
            ShowScore();
            if (m_Match.Over)
            {
                State = Phase.Over;
                Say(m_Match.Result > 0 ? UiTerm.BattleWin : m_Match.Result < 0 ? UiTerm.BattleLose : UiTerm.BattleDraw);
                Debug.Log($"[RoomOrchestra] Echo Battle: over, {m_Match.MyScore} to {m_Match.TheirScore}");
                CloseLink();
                ReleaseInstruments();
                conductor?.SetSongMuted(false);
                return;
            }
            if (m_Match.ICall)
            {
                m_Echoing = false;
                CountIn(Bar + 1);
            }
            else
            {
                State = Phase.WaitingForThem;
                Say(UiTerm.BattleTheyCall);
            }
        }

        // A turn waits for the player (owner, 2026-12-05: "the pacing is still way too fast"): the card says it's their
        // turn and shows GO (and, for an echo, AGAIN to hear the call again). GO opens the turn: the notes and seconds
        // left count down; DONE or the last note ends it. Timing is scored from each player's first note.
        void CountIn(long _)
        {
            State = Phase.CountIn;
            m_ButtonsFor = (Phase)(-1); // GO, and AGAIN for an echo
            Say(m_Echoing ? UiTerm.BattleReadyEcho : UiTerm.BattleReadyCall);
            m_Headline = status != null ? status.text : "";
            m_HeardShown = -1;
            m_PulseUntil = Time.time + PulseSeconds; // your turn: noticed
            Debug.Log($"[RoomOrchestra] Echo Battle: our turn to {(m_Echoing ? "echo" : "call")}; waiting for GO");
        }

        void StartRecording()
        {
            State = Phase.Recording;
            m_Recorded.Clear();
            m_RecordStartDsp = AudioSettings.dspTime;
            m_RecordEndDsp = m_RecordStartDsp + (conductor?.Clock != null ? conductor.Clock.BarDuration * EchoBattleRules.PhraseBars : 11.0);
            Say(m_Echoing ? UiTerm.BattleEcho : UiTerm.BattleYourCall);
            if (!m_Echoing) SayIdea();
            m_Headline = status != null ? status.text : "";
            m_LeftShown = m_SecondsShown = -1;
            ShowLeft();
            Debug.Log("[RoomOrchestra] Echo Battle: GO");
        }

        // The other player's call, played on this headset's own furniture and from the card itself, starting at the next
        // bar that is at least ListenLead away (a call arriving late in a bar once lost its first notes); then our
        // count-in and echo. Owner, 2026-12-05: "ensure the players can successfully hear the notes of the other, it felt
        // unreliable": the card is always in front of the player, the furniture may be across the room.
        void Listen(IReadOnlyList<PhraseNote> phrase)
        {
            State = Phase.Listening;
            m_Heard = new List<PhraseNote>(phrase);
            m_HeardShown = -1;
            Say(phrase.Count > 0 ? UiTerm.BattleListen : UiTerm.BattleNothing, phrase.Count);
            m_Headline = status != null ? status.text : "";
            PlayHeard(phrase);
        }

        // Plays a call here from the next bar at least ListenLead away: on the furniture, and from the card.
        void PlayHeard(IReadOnlyList<PhraseNote> phrase)
        {
            if (conductor == null || conductor.Clock == null) { m_ListenBar = Bar + 1; m_ListenEnd = m_ListenBar + 1; return; }
            double now = AudioSettings.dspTime;
            m_ListenBar = Bar + 1;
            if (conductor.Clock.TimeOf(m_ListenBar, 0) - now < ListenLead) m_ListenBar++;
            m_ListenEnd = m_ListenBar + EchoBattleRules.LastStep(phrase) / MusicClock.StepsPerBar + 1; // the bars it takes, then the count-in
            int played = 0;
            foreach (var note in phrase)
            {
                // on the same instrument here; if this room doesn't have it (the players chose different ones), on this
                // room's furniture in the caller's instrument's own sound: every called note is always heard
                var target = InstrumentTarget.Find(note.Instrument);
                AudioClip[] sound = null;
                if (target == null)
                {
                    target = InstrumentTarget.Active.Count > 0 ? InstrumentTarget.Active[played % InstrumentTarget.Active.Count] : null;
                    sound = InstrumentPacks.Instance != null && InstrumentPacks.Instance.Current != null ? InstrumentPacks.Instance.Current.For(note.Instrument) : null;
                }
                if (target == null) continue;
                double at = conductor.Clock.TimeOf(m_ListenBar, note.Step);
                target.PlayHeardAt(note.Note, at, HeardOnFurniture, sound);
                PlayOnCard(target.ClipFor(note.Note, sound), at);
                played++;
            }
            Debug.Log($"[RoomOrchestra] Echo Battle: their call plays here from bar {m_ListenBar} ({played} of {phrase.Count} notes, starts in {conductor.Clock.TimeOf(m_ListenBar, 0) - now:F2} s)");
        }

        // The call's notes from the card: not placed in the room (2D), so they're heard wherever the furniture is.
        void PlayOnCard(AudioClip clip, double at)
        {
            if (clip == null || card == null) return;
            if (m_CardVoices == null)
            {
                m_CardVoices = new AudioSource[EchoBattleRules.MaxNotes];
                for (int i = 0; i < m_CardVoices.Length; i++)
                {
                    var v = card.gameObject.AddComponent<AudioSource>();
                    v.playOnAwake = false;
                    v.spatialBlend = 0f;
                    v.volume = HeardOnCard;
                    m_CardVoices[i] = v;
                }
            }
            var voice = m_CardVoices[m_NextCardVoice++ % m_CardVoices.Length];
            voice.clip = clip;
            if (at <= AudioSettings.dspTime + 0.005) voice.Play(); else voice.PlayScheduled(at);
        }

        /// <summary>The voices the other player's call plays through on the card (tests).</summary>
        public IReadOnlyList<AudioSource> CardVoices => m_CardVoices ?? new AudioSource[0];

        void NextTurnSoon()
        {
            State = Phase.Between;
            m_NextTurnAt = Time.time + ResultSeconds;
        }

        void Tick()
        {
            long bar = Bar;
            if (m_SayAgainAt >= 0f && Time.time >= m_SayAgainAt)
            {
                m_SayAgainAt = -1f;
                if (status != null && m_SaidBefore != null && status.text == UiText.Get(UiTerm.BattleLocked, Localization.Current)) status.text = m_SaidBefore;
            }
            switch (State)
            {
                case Phase.Pairing: // nobody yet: say what to check (once)
                    if (!m_StillLookingSaid && Time.time - m_PairingSince >= StillLookingSeconds)
                    {
                        m_StillLookingSaid = true;
                        Say(UiTerm.BattleStillLooking);
                    }
                    break;
                case Phase.Setup:
                    MatchTheHost();
                    break;
                case Phase.Listening:
                    ShowHeard();
                    if (bar >= m_ListenEnd)
                    {
                        m_Match.StartEcho();
                        m_Echoing = true;
                        CountIn(bar);
                    }
                    break;
                case Phase.CountIn:
                    if (m_Echoing && bar < m_ListenEnd) ShowHeard(); // AGAIN: the names as they play
                    break;
                case Phase.Recording:
                    if (AudioSettings.dspTime >= m_RecordEndDsp || NotesLeft <= 0) EndRecording();
                    else ShowLeft();
                    break;
                case Phase.Between:
                    if (m_NextTurnAt >= 0f && Time.time >= m_NextTurnAt) BeginTurn();
                    break;
            }
        }

        void EndRecording()
        {
            if (m_Recorded.Count > 0)
            {
                int first = int.MaxValue;
                foreach (var n in m_Recorded) first = Mathf.Min(first, n.Step);
                for (int i = 0; i < m_Recorded.Count; i++) m_Recorded[i] = new PhraseNote(m_Recorded[i].Instrument, m_Recorded[i].Note, m_Recorded[i].Step - first);
            }
            if (m_Echoing)
            {
                int round = m_Match.Round; // the round this echo belongs to (scoring moves the match on)
                int points = m_Match.Echoed(m_Recorded, type => InstrumentTarget.Find(type) != null);
                m_Link?.Send("SCORE", $"{round}|{points}");
                Say(UiTerm.BattleGotPoints, points);
                Debug.Log($"[RoomOrchestra] Echo Battle: our echo scored {points}");
                NextTurnSoon();
            }
            else
            {
                m_Match.Called(m_Recorded);
                m_Link?.Send("CALL", $"{m_Match.Round}|{EchoBattleRules.Encode(m_Recorded)}");
                State = Phase.WaitingForThem;
                Say(UiTerm.BattleTheyEcho);
                Debug.Log($"[RoomOrchestra] Echo Battle: our call sent ({EchoBattleRules.Encode(m_Recorded)})");
            }
            ShowScore();
        }

        // Every note played while recording counts (heard from the hit itself, so a full ring never loses one).
        void OnHit(MusicalHitEvent hit)
        {
            if (State != Phase.Recording || m_Recorded.Count >= EchoBattleRules.MaxNotes || conductor?.Clock == null) return;
            int step = Mathf.Clamp(Mathf.RoundToInt((float)((hit.CreatedAtDspTime - m_RecordStartDsp) / conductor.Clock.StepDuration)), 0, EchoBattleRules.PhraseSteps - 1); // from GO
            m_Recorded.Add(new PhraseNote(hit.Target, hit.Note.Index, step));
            ShowLeft();
        }

        // During a battle every note is a one-shot: it sounded; it comes straight back out of the song (by its own id,
        // so the player's set-aside song is never touched).
        void OnNoteAdded(EchoEvent echo)
        {
            if (!InBattle || conductor == null) return;
            conductor.RemoveEcho(echo.StableId);
        }

        /// <summary>Notes still to play this turn: up to 4 for a call; as many as the call had for an echo.</summary>
        int NotesLeft => (m_Echoing && m_Match != null && m_Match.LastCall.Count > 0 ? m_Match.LastCall.Count : EchoBattleRules.MaxNotes) - m_Recorded.Count;

        // Under GO: the notes and seconds left (owner, 2026-12-05: "an indicator letting you know how many throws you
        // have remaining").
        void ShowLeft()
        {
            if (status == null || conductor?.Clock == null || State != Phase.Recording) return;
            double end = m_RecordEndDsp;
            int seconds = Mathf.Max(0, Mathf.CeilToInt((float)(end - AudioSettings.dspTime)));
            int left = Mathf.Max(0, NotesLeft);
            if (left == m_LeftShown && seconds == m_SecondsShown) return;
            m_LeftShown = left; m_SecondsShown = seconds;
            status.text = m_Headline + "\n" + string.Format(UiText.Get(UiTerm.BattleLeft, Localization.Current), left, seconds);
        }

        // While their call plays: the names of the notes heard so far, so it can be seen as well as heard.
        void ShowHeard()
        {
            if (status == null || conductor?.Clock == null || m_Heard.Count == 0) return;
            double now = AudioSettings.dspTime;
            int heard = 0;
            var names = new List<string>();
            foreach (var note in m_Heard)
                if (conductor.Clock.TimeOf(m_ListenBar, note.Step) <= now) { heard++; names.Add(NoteMapping.NoteName(note.Note)); }
            if (heard == m_HeardShown) return;
            m_HeardShown = heard;
            status.text = heard == 0 ? m_Headline : m_Headline + "\n" + string.Join("  ·  ", names);
        }

        // ---- The card's words ----
        void Say(UiTerm term, params object[] args)
        {
            if (status == null) return;
            string text = UiText.Get(term, Localization.Current);
            status.text = args.Length > 0 ? string.Format(text, args) : text;
        }

        int m_IdeaSeed = -1;

        /// <summary>A tune idea under "GO! Drop your beat" (PICO review of v5.0.1: "Can you add more example songs?"):
        /// a different well-known tune each round, its notes spelled out; any call is still fine.</summary>
        void SayIdea()
        {
            if (status == null || m_Match == null) return;
            if (m_IdeaSeed < 0) m_IdeaSeed = Random.Range(0, EchoBattleRules.TuneIdeas.Length);
            var idea = EchoBattleRules.IdeaFor(m_Match.Round, m_IdeaSeed);
            var lang = Localization.Current;
            status.text += "\n" + string.Format(UiText.Get(UiTerm.BattleIdea, lang), UiText.Get(idea.Name, lang), EchoBattleRules.NoteNames(idea.Notes));
            Debug.Log($"[RoomOrchestra] Echo Battle: tune idea {idea.Name} ({EchoBattleRules.NoteNames(idea.Notes)})");
        }

        void SetScore(string text)
        {
            if (score != null) score.text = text;
        }

        void ShowScore()
        {
            if (m_Match == null) return;
            var lang = Localization.Current;
            SetScore(string.Format(UiText.Get(UiTerm.BattleRound, lang), Mathf.Min(m_Match.Round, EchoBattleRules.Rounds)) + "\n" +
                     string.Format(UiText.Get(UiTerm.BattleScore, lang), m_Match.MyScore, m_Match.TheirScore));
        }

        // Android delivers broadcast packets only to an app holding a Wi-Fi multicast lock.
        sealed class AndroidMulticast
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidJavaObject m_Lock;
#endif
            public static AndroidMulticast Acquire()
            {
                var held = new AndroidMulticast();
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var wifi = activity.Call<AndroidJavaObject>("getSystemService", "wifi");
                    held.m_Lock = wifi.Call<AndroidJavaObject>("createMulticastLock", "LittleEchoesBattle");
                    held.m_Lock.Call("setReferenceCounted", false);
                    held.m_Lock.Call("acquire");
                }
                catch (System.Exception e) { Debug.LogWarning($"[RoomOrchestra] Echo Battle: no Wi-Fi multicast lock ({e.Message}); finding a host may fail"); }
#endif
                return held;
            }

            public void Release()
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try { m_Lock?.Call("release"); } catch (System.Exception) { }
                m_Lock = null;
#endif
            }
        }
    }
}
