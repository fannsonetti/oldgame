using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// One player carrying another who cannot walk. The world's authority decides who carries whom and breaks the hold
    /// when either can no longer take part; every machine then places the carried body from the carrier's. Health is
    /// never touched: the carried player goes on bleeding and healing on their own machine.
    /// </summary>
    public sealed class PlayerCarry : MonoBehaviour
    {
        public const float Reach = 2.2f;
        public PlayerCarry Carrying { get; private set; }
        public PlayerCarry CarriedBy { get; private set; }
        /// <summary>The player the local view rests on who could be lifted now (or why not: <see cref="Why"/>).</summary>
        public PlayerCarry Candidate { get; private set; }
        public string Why { get; private set; }
        /// <summary>Set on a guest: ask the host instead of deciding here.</summary>
        [System.NonSerialized] public System.Action<PlayerCarry> Request;
        /// <summary>This player started or stopped carrying.</summary>
        public event System.Action<PlayerCarry> Changed;

        public PlayerMotor Motor { get; private set; }
        public AnatomicalHealth Health { get; private set; }
        CharacterPresentation presentation;
        public CharacterPresentation Presentation => presentation ? presentation : presentation = GetComponentInChildren<CharacterPresentation>();
        GameplaySession session;
        LocalPlayerInput input; PlayerInteraction hands; WorldMarkers marks;

        void Awake() { Motor = GetComponent<PlayerMotor>(); Health = GetComponent<AnatomicalHealth>(); input = GetComponent<LocalPlayerInput>(); }
        public void Bind(GameplaySession owner) => session = owner;

        /// <summary>Down for good: legs broken, destroyed or severed beyond walking on, but alive.</summary>
        public static bool CannotWalk(AnatomicalHealth h) => h.Mode == LocomotionMode.Crawling || h.Mode == LocomotionMode.Immobilized;
        static bool Able(AnatomicalHealth h) => h.Mode == LocomotionMode.Standing && h.Functional(BodyPart.LeftArm) && h.Functional(BodyPart.RightArm);

        /// <summary>Why <paramref name="carrier"/> cannot lift <paramref name="target"/>, or null if it can.</summary>
        public static string Refusal(PlayerCarry carrier, PlayerCarry target, float reach = Reach)
        {
            if (!carrier || !target || carrier == target || !CannotWalk(target.Health)) return "Nobody to carry";
            if (carrier.CarriedBy || !Able(carrier.Health)) return "You are too hurt to carry anyone";
            if (target.CarriedBy) return "Already being carried";
            if (carrier.Carrying) return "Your arms are full";
            var body = carrier.Presentation;
            if (body && (body.Held == ItemId.Log || body.Held == ItemId.Carcass)) return "Put down your load first";
            if ((carrier.transform.position - target.transform.position).sqrMagnitude > reach * reach) return "Too far";
            var rest = target.GetComponent<PlayerRest>(); if (rest && rest.Bed != 0) return "Asleep";
            return null;
        }

        /// <summary>Lift <paramref name="target"/>, or put down with null.</summary>
        public void Ask(PlayerCarry target)
        {
            if (target == Carrying) return;
            if (Request != null) Request(target);
            else if (!target || Refusal(this, target) == null) Set(target);
        }

        /// <summary>Applies the authority's decision.</summary>
        public void Set(PlayerCarry target)
        {
            if (target == Carrying || target && (target == this || target.CarriedBy)) return;
            var old = Carrying;
            if (old) { Carrying = null; old.CarriedBy = null; old.Released(this); }
            if (target)
            {
                Carrying = target; target.CarriedBy = this;
                target.Motor.Held(true); target.LetGoOfEverything();
                if (hands) LetGoOfEverything();
            }
            if (TryGetComponent(out Inventory pack)) pack.CarryingPlayer = Carrying;
            Changed?.Invoke(this);
        }

        // arms must be free: the local player puts down a load and stows what is in hand
        void LetGoOfEverything()
        {
            if (!input || !input.isLocalPlayer) return;
            var hud = FindObjectOfType<GameplayHud>(); if (hud) hud.EmptyHands(true);
        }

        // set down in front of the carrier, or wherever there is room beside or behind them
        void Released(PlayerCarry carrier)
        {
            Motor.Held(false);
            if (Health.IsDead || !carrier) return;
            var from = carrier.transform.position + Vector3.up * .9f; var at = carrier.transform.position;
            foreach (var way in new[] { carrier.transform.forward, carrier.transform.right, -carrier.transform.right, -carrier.transform.forward })
            {
                if (Physics.SphereCast(from, .25f, way, out _, .9f, Motor.environmentMask, QueryTriggerInteraction.Ignore)) continue;
                at = carrier.transform.position + way * .9f; break;
            }
            if (Physics.Raycast(at + Vector3.up * .9f, Vector3.down, out var ground, 6, Motor.environmentMask, QueryTriggerInteraction.Ignore)) at.y = ground.point.y + .04f;
            Motor.Teleport(at, Quaternion.Euler(0, carrier.transform.eulerAngles.y, 0));
        }

        void Update()
        {
            if (Carrying && session && session.HasWorldAuthority && (!Able(Health) || !CannotWalk(Carrying.Health))) Set(null);
            Candidate = null; Why = null;
            if (!input || !input.isLocalPlayer || !input.Active || !input.view || Carrying || CarriedBy || Health.IsIncapacitated || !session) return;
            if (!hands) hands = GetComponent<PlayerInteraction>();
            var sight = input.view.transform; float best = .9f;
            foreach (var other in session.Players.Values)
            {
                if (!other || other == Motor || !other.TryGetComponent(out PlayerCarry them) || !CannotWalk(them.Health) || them.CarriedBy) continue;
                if ((other.transform.position - transform.position).sqrMagnitude > Reach * Reach) continue;
                float facing = Vector3.Dot(sight.forward, (other.transform.position + Vector3.up * .25f - sight.position).normalized);
                if (facing > best) { best = facing; Candidate = them; }
            }
            if (!Candidate) return;
            Why = Refusal(this, Candidate) ?? (hands && hands.Hauling ? "Put down your load first" : GetComponent<PlayerStamina>().Current <= .01f ? "Too exhausted to carry anyone" : null);
            if (!marks) marks = FindObjectOfType<WorldMarkers>();
            if (marks) marks.Hint(Candidate.transform.position + Vector3.up * .5f, "Carry wounded", Why ?? "Cannot walk", Why == null);
            if (Why == null && LocalPlayerInput.Pressed("Interact")) Ask(Candidate);
        }

        void OnDestroy()
        {
            // disconnected, either way round
            if (Carrying) Set(null);
            if (CarriedBy) CarriedBy.Set(null);
        }
    }
}
