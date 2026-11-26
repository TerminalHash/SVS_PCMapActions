#nullable enable
using System;
using Manager;
using SaveData;
using SV;
using SV.Chara;
using UnityEngine;

namespace SVS_PCMapActions
{
    /// <summary>
    /// Vanilla map masturbation for the player character.
    ///
    /// The game implements this as the idle behaviour SVIdleSetMotion: it marks
    /// CharactersGameParameter.isMasturbation, remembers MasturbatingMap, widens
    /// the idle window to 20-30 s and plays one of the low-poly masturbation
    /// animations (38 stand / 39 floor / 40 chair / 41 desk). Witnessing is not
    /// driven from here — WitnessChara/ReactionManager read the same flag plus
    /// the playing animation, so setting the flag is what makes NPCs notice it.
    /// The manual HUD action bypasses the random roll, the auto-mode gate, the
    /// privacy/one-map gates and (optionally) the RUT gate; it keeps the
    /// adult-content, busy-state and 3D-map checks.
    /// </summary>
    internal static class MasturbationAction
    {
        private const int AnimStand = 38;
        private const int AnimFloor = 39;
        private const int AnimChair = 40;
        private const int AnimDesk = 41;

        private static bool _active;
        private static AI? _ai;
        private static BehaviourController? _bc;
        private static CharactersGameParameter? _param;
        private static Vector3 _startPosition;
        private static int _startMap;
        private static int _savedWaitMin;
        private static int _savedWaitMax;
        private static float _startedAt;

        internal static bool IsActive => _active;

        internal static void Toggle()
        {
            if (_active) Stop(true);
            else StartAction();
        }

        private static void StartAction()
        {
            bool savedWait = false;
            try
            {
                if (!Manager.GameSystem.IsAddH)
                {
                    Plugin.Warn("[Masturbation] Adult content (IsAddH) is off.");
                    return;
                }

                AI? ai = GameChara.PlayerAI;
                if (ai == null)
                {
                    Plugin.Warn("[Masturbation] Player AI is not available.");
                    return;
                }

                BehaviourController? bc = ai.BehaviourCtrl;
                Actor? actor = ai.charaData;
                if (bc == null || actor == null)
                {
                    Plugin.Warn("[Masturbation] Player controller or actor is missing.");
                    return;
                }

                CharactersGameParameter? param = actor.charasGameParam;
                if (param == null)
                {
                    Plugin.Warn("[Masturbation] Player game parameter is missing.");
                    return;
                }

                if (!SimulationManager.IsPlayerAction(true))
                {
                    Plugin.Warn("[Masturbation] Player is already doing another action.");
                    return;
                }

                MapManager? map = MapManager.Instance;
                if (map == null)
                {
                    Plugin.Warn("[Masturbation] MapManager is not ready.");
                    return;
                }

                if (map.Is2DMap(bc.NowMapID))
                {
                    Plugin.Warn("[Masturbation] Masturbation is not available on a 2D map.");
                    return;
                }

                if (!Plugin.PassHorny.Value && param.state.State != StateParameter.StateKind.RUT)
                {
                    MapActionMessage.Show(
                        "* You're not horny enough for masturbating!\n" +
                        "Your mood is: " + MoodName(param.state.State));
                    return;
                }

                // The vanilla idle behaviour may have started it already; the
                // menu then acts as the stop button.
                if (param.isMasturbation)
                {
                    param.isMasturbation = false;
                    bc.Stop(true);
                    Plugin.Info("[Masturbation] Stopped the existing vanilla state.");
                    return;
                }

                // Select the pose from the CURRENT nowAnimPtn before Stop()
                // resets it. IsChair/IsDesk read that field.
                int animation = SelectAnimation(bc);

                // Stop the current path/idle animation before taking the state.
                _ai = ai;
                _bc = bc;
                _param = param;
                bc.Stop(true);

                _savedWaitMin = bc.WaitIdleTimeMin;
                _savedWaitMax = bc.WaitIdleTimeMax;
                savedWait = true;
                int duration = Mathf.Max(1, Plugin.Duration.Value);
                bc.WaitIdleTimeMin = duration;
                bc.WaitIdleTimeMax = duration;

                param.isMasturbation = true;
                param.MasturbatingMap = bc.NowMapID;

                // 0.2 s is the transition used by SVIdleSetMotion (DAT_183eca738).
                ai.SetLowpolyAnimation(animation, false, true, 0.2f, false);

                _startPosition = ai.transform.position;
                _startMap = bc.NowMapID;
                _startedAt = Time.unscaledTime;
                _active = true;

                Plugin.Info($"[Masturbation] Started on map {_startMap} with animation {animation}.");
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Masturbation] Start failed: {ex}");
                try
                {
                    if (_param != null) _param.isMasturbation = false;
                    if (savedWait) RestoreWaitTimes();
                    _active = false;
                    ResetState();
                }
                catch { }
            }
        }

        // Same mood order as SVS_SixthSense's Resources sprites:
        // 00_happy, 01_shy, 02_jealous, 03_angry, 04_sad, 05_calm,
        // 06_horny, 07_serious, 08_tension, 09_normal.
        private static string MoodName(StateParameter.StateKind kind)
        {
            switch (kind)
            {
                case StateParameter.StateKind.UPLIFT: return "Happy";
                case StateParameter.StateKind.SHYNESS: return "Shy";
                case StateParameter.StateKind.JEALOUSY: return "Jealous";
                case StateParameter.StateKind.ANGER: return "Angry";
                case StateParameter.StateKind.DISAPPOINTMENT: return "Sad";
                case StateParameter.StateKind.PEACEOFMIND: return "Calm";
                case StateParameter.StateKind.RUT: return "Horny";
                case StateParameter.StateKind.EARNESTNESS: return "Serious";
                case StateParameter.StateKind.TENSION: return "Tension";
                case StateParameter.StateKind.NORMAL: return "Normal";
                default: return "Unknown";
            }
        }

        // Same pose selection as SVIdleSetMotion.OnUpdate: chair/desk are exact,
        // otherwise a 50/50 stand-or-floor roll.
        private static int SelectAnimation(BehaviourController bc)
        {
            try
            {
                AnimationCtrlManager? anim = AnimationCtrlManager.Instance;
                if (anim != null)
                {
                    if (anim.IsChair(bc)) return AnimChair;
                    if (anim.IsDesk(bc)) return AnimDesk;
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Masturbation] Pose check failed, using floor/stand: {ex.Message}");
            }

            return UnityEngine.Random.value < 0.5f ? AnimStand : AnimFloor;
        }

        internal static void Tick()
        {
            if (!_active) return;

            try
            {
                if (_ai == null || _bc == null || _param == null)
                {
                    ResetState();
                    return;
                }

                // Scene/character replacement.
                if (GameChara.PlayerAI != _ai) { Stop(false); return; }
                if (_bc.NowMapID != _startMap) { Stop(false); return; }
                if (!SimulationManager.IsPlayerAction(true)) { Stop(false); return; }

                // Vanilla SVIdleWait.OnUpdate clears the flag when the idle wait
                // expires, which is the natural end of the animation.
                if (!_param.isMasturbation)
                {
                    bool natural = Time.unscaledTime - _startedAt >= NaturalEndThreshold();
                    _active = false;
                    RestoreWaitTimes();
                    if (natural) ApplyReliefMood(_param);
                    ResetState();
                    return;
                }

                // Stop() can leave a decaying velocity for a frame or two.
                if (Time.unscaledTime - _startedAt < 0.5f) return;

                // Clicking a map target makes the PC walk. Movement means the
                // player wants to leave the pose, so cancel without stopping the
                // new path. Position is used instead of NowSpeed because Stop()
                // can leave a decaying velocity value for a few frames.
                if (Vector3.Distance(_ai.transform.position, _startPosition) > 0.1f)
                {
                    Stop(false);
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Masturbation] Tick failed: {ex.Message}");
                Stop(false);
            }
        }

        /// <param name="stopMovement">
        /// true when the action is cancelled from the menu (return to idle);
        /// false when the game or the player is already changing the pose.
        /// </param>
        internal static void Stop(bool stopMovement)
        {
            if (!_active)
            {
                ResetState();
                return;
            }

            try
            {
                if (_param != null) _param.isMasturbation = false;
                RestoreWaitTimes();
                if (stopMovement && _bc != null) _bc.Stop(true);
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Masturbation] Stop failed: {ex.Message}");
            }

            _active = false;
            ResetState();
            Plugin.Info("[Masturbation] Stopped.");
        }

        private static void RestoreWaitTimes()
        {
            if (_bc == null) return;
            try
            {
                _bc.WaitIdleTimeMin = _savedWaitMin;
                _bc.WaitIdleTimeMax = _savedWaitMax;
            }
            catch { }
        }

        // SVIdleWait waits RandomRangeInt(min, max) seconds. Our option can be
        // clamped back to the vanilla 20-30 s window by SVIdleSetMotion, so use
        // the smaller of the two and leave a second of slack.
        private static float NaturalEndThreshold()
        {
            int configured = Mathf.Max(1, Plugin.Duration.Value);
            return Mathf.Max(1f, Mathf.Min(configured, 20) - 1f);
        }

        // Same stock change the game uses when a condition shifts a mood:
        // refill the short stock with Happy (UPLIFT) and Calm (PEACEOFMIND) in
        // equal numbers, then recompute the cached State.
        private static void ApplyReliefMood(CharactersGameParameter param)
        {
            if (!Plugin.ReliefMood.Value) return;
            try
            {
                StateParameter state = param.state;
                var add = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(
                    (int)StateParameter.StateKind.TOTAL);
                add[(int)StateParameter.StateKind.UPLIFT] = 5;
                add[(int)StateParameter.StateKind.PEACEOFMIND] = 5;
                state.ShortStockCalc(add, 10);
                state.LongStockCalc();
                state.GetNowState();
                Plugin.Info($"[Masturbation] Natural end, mood is now {MoodName(state.State)}.");
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Masturbation] Mood change failed: {ex.Message}");
            }
        }

        private static void ResetState()
        {
            _ai = null;
            _bc = null;
            _param = null;
        }
    }
}
