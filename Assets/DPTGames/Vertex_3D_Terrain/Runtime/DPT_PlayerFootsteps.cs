using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    public enum DPT_FootstepTiming { [InspectorName("Distance Travelled")] Distance = 0, [InspectorName("Animation Events")] AnimationEvents = 1 }
    public partial class DPT_PlayerSurfaceEffects
    {
        public DPT_FootstepTiming footstepTiming;
        [Tooltip("Distance travelled between alternating footsteps. Animation Events mode calls EmitFootstep from the animation instead.")]
        [Min(.05f)] public float stepDistance = .6f;
        [Tooltip("Distance from the centre sampling point to each foot, measured across the surface.")]
        [Min(0)] public float footSpacing = .09f;
        [Min(1)] public int maximumFootprints = 128;
        [Min(0)] public float footprintDistance = 60;
        [Range(1, 32)] public int maximumFootstepSounds = 8;
        [Tooltip("Maximum gap between the foot point and surface for footsteps and landing contact. Keep the foot point near the sole.")]
        [Min(.001f)] public float footContactDistance = .06f;
        DPT_SurfaceAudioPool footstepSounds;
        DPT_MathFootprintPool footprintPool;
        float footstepCarry;
        int footstepRule = -1;
        bool leftFoot = true, movingFeet;
        public int FootprintCount => footprintPool?.Count ?? 0;
        public int FootstepSoundCount => footstepSounds?.PlayingCount ?? 0;
        void ResetFootsteps() { ResetStride(); leftFoot = true; }
        void ReleaseFootsteps()
        {
            footstepSounds?.Dispose(); footprintPool?.Dispose(); footstepSounds = null; footprintPool = null; ResetFootsteps();
        }
        bool FootContact(Vector3 foot, RaycastHit hit) => Vector3.Dot(foot - hit.point, transform.up) <= Mathf.Max(.001f, footContactDistance);
        void TickFootsteps(float delta, Vector3 foot, Vector3 travel, bool hasSurface, RaycastHit hit, SurfaceRules rules)
        {
            if (footprintPool != null) { footprintPool.Layer = Mathf.Clamp(visualLayer, 0, 31); footprintPool.SetLimits(maximumFootprints, footprintDistance); footprintPool.Tick(delta); }
            footstepSounds?.SetLimit(Mathf.Clamp(maximumFootstepSounds, 1, 32));
            if (!Application.isPlaying || !isActiveAndEnabled || delta <= 0 || travel.sqrMagnitude > maximumMovementStep * maximumMovementStep ||
                !hasSurface || !FootContact(foot, hit)) { ResetStride(); return; }
            int rule = rules.footprint >= 0 ? rules.footprint : rules.audio;
            float distance = Vector3.ProjectOnPlane(travel, hit.normal).magnitude;
            if (rule < 0 || distance / delta < Mathf.Max(.01f, effects[rule].minimumMovementSpeed)) { ResetStride(); return; }
            if (footstepRule != rule) ResetStride();
            footstepRule = rule;
            if (footstepTiming != DPT_FootstepTiming.Distance) return;
            if (!movingFeet) { movingFeet = true; MakeFootstep(foot - travel, distance / delta); }
            float stride = Mathf.Max(.05f, stepDistance), before = footstepCarry;
            footstepCarry += distance;
            int steps = Mathf.Min(4, Mathf.FloorToInt(footstepCarry / stride));
            for (int i = 0; i < steps; i++)
            {
                float t = Mathf.Clamp01((stride - before + i * stride) / Mathf.Max(.0001f, distance));
                MakeFootstep(Vector3.Lerp(foot - travel, foot, t), distance / delta);
            }
            if (steps > 0) footstepCarry %= stride;
        }
        void ResetStride() { footstepCarry = 0; footstepRule = -1; movingFeet = false; }
        public void EmitFootstep()
        { if (Application.isPlaying && isActiveAndEnabled && enableSurfaceEffects) MakeFootstep(FootPosition); }

        void MakeFootstep(Vector3 centre, float movementSpeed = float.PositiveInfinity)
        {
            if (!TrySurface(centre, out var centralHit, out _) || !FootContact(centre, centralHit)) return;
            Vector3 side = Vector3.ProjectOnPlane(transform.right, centralHit.normal).normalized;
            Vector3 position = centre + side * (Mathf.Max(0, footSpacing) * (leftFoot ? -1 : 1));
            if (!TrySurface(position, out var hit, out int biome)) return;
            var rules = ResolveRules(biome, movementSpeed);
            int soundRule = rules.audio, printRule = rules.footprint;
            if (soundRule < 0 && printRule < 0) return;
            if (soundRule >= 0)
            {
                footstepSounds ??= new DPT_SurfaceAudioPool(transform, Mathf.Clamp(maximumFootstepSounds, 1, 32));
                footstepSounds.Play(hit.point, effects[soundRule].footstepAudio);
            }
            if (printRule >= 0)
            {
                footprintPool ??= new DPT_MathFootprintPool(transform, maximumFootprints, footprintDistance);
                footprintPool.Layer = Mathf.Clamp(visualLayer, 0, 31);
                footprintPool.Add(hit, transform.forward, leftFoot, effects[printRule].footprints);
            }
            leftFoot = !leftFoot;
        }
    }
}
