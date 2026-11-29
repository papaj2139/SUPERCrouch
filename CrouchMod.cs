using System;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(SuperhotCrouch.CrouchMod), "SuperhotCrouch", "1.0.0", "Natalie")]
[assembly: MelonColor(255, 220, 40, 40)]

namespace SuperhotCrouch
{
    public class CrouchMod : MelonMod
    {
        private MelonPreferences_Category _prefs;
        private MelonPreferences_Entry<KeyCode> _holdKey;
        private MelonPreferences_Entry<KeyCode> _toggleKey;
        private MelonPreferences_Entry<float> _crouchHeightScale;
        private MelonPreferences_Entry<float> _crouchSpeedMultiplier;
        private MelonPreferences_Entry<float> _transitionSpeed;
        private MelonPreferences_Entry<bool> _crouchMovesTime;

        //tracked player state
        private PlayerController _trackedPlayer;
        private CharacterController _cc;
        private float _standHeight;
        private Vector3 _standCenter;
        private float _standRadius;

        //bullet hitbox (CustomCollider)
        private Transform _customColliderTransform;
        private Collider _customCollider;
        private float _origCapHeight;
        private Vector3 _origCapCenter;
        private Vector3 _origBoxSize;
        private Vector3 _origBoxCenter;
        private float _origSphereRadius;
        private Vector3 _origSphereCenter;
        private Vector3 _origCustomLocalScale;

        //secondary cylinder hitbox (ExactCyllinderCollisionChecker)
        private ExactCyllinderCollisionChecker _exactChecker;
        private float _origExactHeight;
        private float _origExactCenterY;

        //optional time shifter for crouch transition
        private InstantTimeShifter _crouchTimeShifter;

        private float _crouchAlpha;
        private bool _toggleCrouched;
        private float _lastAppliedScale = 1f;

        internal static float CurrentSpeedMultiplier { get; private set; } = 1f;

        public override void OnInitializeMelon()
        {
            _prefs = MelonPreferences.CreateCategory("SuperhotCrouch", "SUPERHOT Crouch Mod");
            _holdKey = _prefs.CreateEntry("HoldCrouchKey", KeyCode.LeftControl, "Hold Crouch Key");
            _toggleKey = _prefs.CreateEntry("ToggleCrouchKey", KeyCode.C, "Toggle Crouch Key");
            _crouchHeightScale = _prefs.CreateEntry("CrouchHeightScale", 0.5f, "Crouch Height Scale (0.35 - 0.85)");
            _crouchSpeedMultiplier = _prefs.CreateEntry("CrouchSpeedMultiplier", 0.65f, "Movement Speed Multiplier While Crouched");
            _transitionSpeed = _prefs.CreateEntry("TransitionSpeed", 10f, "Crouch Transition Speed");
            _crouchMovesTime = _prefs.CreateEntry("CrouchMovesTime", false, "Advance Time Slightly While Crouching/Standing");

            LoggerInstance.Msg($"Loaded! Hold [{_holdKey.Value}] or toggle [{_toggleKey.Value}] to crouch.");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            ResetTrackedPlayer();
        }

        private void ResetTrackedPlayer()
        {
            _trackedPlayer = null;
            _cc = null;
            _customColliderTransform = null;
            _customCollider = null;
            _exactChecker = null;
            _crouchTimeShifter = null;
            _crouchAlpha = 0f;
            _toggleCrouched = false;
            _lastAppliedScale = 1f;
            CurrentSpeedMultiplier = 1f;
        }

        private void BindPlayer(PlayerController player)
        {
            ResetTrackedPlayer();

            _trackedPlayer = player;
            _cc = player.GetComponent<CharacterController>();
            if (_cc == null)
            {
                return;
            }

            _standHeight = _cc.height;
            _standCenter = _cc.center;
            _standRadius = _cc.radius;

            CustomCollider customCol = null;
            if (PlayerActions.CURRENT != null && PlayerActions.CURRENT.customCollider != null)
            {
                customCol = PlayerActions.CURRENT.customCollider;
            }
            else
            {
                customCol = player.GetComponentInChildren<CustomCollider>();
            }

            if (customCol != null)
            {
                _customColliderTransform = customCol.transform;
                _customCollider = customCol.GetComponent<Collider>();
                _origCustomLocalScale = _customColliderTransform.localScale;

                if (_customCollider is CapsuleCollider cap)
                {
                    _origCapHeight = cap.height;
                    _origCapCenter = cap.center;
                }
                else if (_customCollider is BoxCollider box)
                {
                    _origBoxSize = box.size;
                    _origBoxCenter = box.center;
                }
                else if (_customCollider is SphereCollider sph)
                {
                    _origSphereRadius = sph.radius;
                    _origSphereCenter = sph.center;
                }
            }

            if (PlayerActions.CURRENT != null && PlayerActions.CURRENT.checker != null)
            {
                _exactChecker = PlayerActions.CURRENT.checker;
            }
            else
            {
                _exactChecker = player.GetComponentInChildren<ExactCyllinderCollisionChecker>();
            }

            if (_exactChecker != null)
            {
                _origExactHeight = _exactChecker.exactHeight;
                _origExactCenterY = _exactChecker.centerY;
            }

            try
            {
                _crouchTimeShifter = TimeControl.GetNewAsymmetricSmoothLinearInstantTimeShifter(0.05f, 0.5f);
            }
            catch
            {
                _crouchTimeShifter = null;
            }
        }

        public override void OnUpdate()
        {
            PlayerController player = PlayerController.Instance;
            if (player == null)
            {
                if (_trackedPlayer != null)
                {
                    ResetTrackedPlayer();
                }
                return;
            }

            if (player != _trackedPlayer)
            {
                BindPlayer(player);
            }

            if (_cc == null || !_cc.enabled)
            {
                CurrentSpeedMultiplier = 1f;
                return;
            }

            if (Pause.PAUSED)
            {
                return;
            }

            PlayerActions actions = PlayerActions.CURRENT;
            if (actions == null || actions.WydmuszkaMode)
            {
                CurrentSpeedMultiplier = 1f;
                return;
            }

            if (actions.state == PlayerState.Dead)
            {
                CurrentSpeedMultiplier = 1f;
                if (_crouchTimeShifter != null)
                {
                    _crouchTimeShifter.CurrentTimeModifier = 0f;
                }
                return;
            }

            if (CameraManager.Instance != null && CameraManager.Instance.IsPhotoModeActive())
            {
                return;
            }

            bool canControl = player.PlayerControlled && !actions.BlockPlayerActions;
            bool wantCrouch = false;

            if (canControl)
            {
                if (Input.GetKeyDown(_toggleKey.Value))
                {
                    _toggleCrouched = !_toggleCrouched;
                }

                if (Input.GetKeyDown(_holdKey.Value))
                {
                    _toggleCrouched = false;
                }

                wantCrouch = Input.GetKey(_holdKey.Value) || _toggleCrouched;
            }
            else
            {
                _toggleCrouched = false;
            }

            //prevent uncrouching into a low ceiling
            if (!wantCrouch && _crouchAlpha > 0.001f && IsCeilingBlocked(player))
            {
                wantCrouch = true;
            }

            float targetAlpha = wantCrouch ? 1f : 0f;
            float prevAlpha = _crouchAlpha;
            float speed = Mathf.Max(1f, _transitionSpeed.Value);
            _crouchAlpha = Mathf.MoveTowards(_crouchAlpha, targetAlpha, speed * Time.unscaledDeltaTime);

            if (_crouchTimeShifter != null)
            {
                bool transitioning = Mathf.Abs(_crouchAlpha - prevAlpha) > 0.0001f;
                _crouchTimeShifter.CurrentTimeModifier = (_crouchMovesTime.Value && transitioning) ? 0.35f : 0f;
            }

            float targetScale = Mathf.Clamp(_crouchHeightScale.Value, 0.35f, 0.85f);
            float desiredScale = Mathf.Lerp(1f, targetScale, _crouchAlpha);

            if (Mathf.Abs(desiredScale - _lastAppliedScale) > 0.0001f)
            {
                ApplyCrouchScale(player, desiredScale);
            }

            float crouchSpeed = Mathf.Clamp(_crouchSpeedMultiplier.Value, 0.1f, 2f);
            CurrentSpeedMultiplier = Mathf.Lerp(1f, crouchSpeed, _crouchAlpha);
        }

        private bool IsCeilingBlocked(PlayerController player)
        {
            float neededClearance = (_standHeight - _cc.height) + 0.08f;
            if (neededClearance <= 0.01f)
            {
                return false;
            }

            Bounds b = _cc.bounds;
            float castRadius = Mathf.Max(0.05f, _standRadius * 0.85f);
            Vector3 origin = new Vector3(b.center.x, b.max.y - castRadius, b.center.z);

            int mask = player.groundLayers.value != 0
                ? player.groundLayers.value
                : ~(1 << player.gameObject.layer);

            return Physics.SphereCast(origin, castRadius, Vector3.up, out _, neededClearance, mask, QueryTriggerInteraction.Ignore);
        }

        private void ApplyCrouchScale(PlayerController player, float desiredScale)
        {
            float minHeight = Mathf.Max(0.2f, _standRadius * 2f + 0.05f);
            float newHeight = Mathf.Max(minHeight, _standHeight * desiredScale);
            float actualScale = _standHeight > 0.001f ? (newHeight / _standHeight) : desiredScale;
            float newCenterY = _standCenter.y * actualScale;

            //match PlayerController.isRaycastGrounded / snapControllerToGround invariant
            //groundRayOrigin.y = transform.position.y - controller.center.y / 2f - controller.height
            float oldEffective = _cc.height + _cc.center.y * 0.5f;
            float newEffective = newHeight + newCenterY * 0.5f;
            float deltaY = newEffective - oldEffective;

            bool shouldShiftTransform = player.IsGrounded;
            if (!shouldShiftTransform && deltaY > 0f)
            {
                //if standing up in mid-air close to a floor, lift transform so feet don't clip through floor
                Vector3 feetPoint = player.transform.position;
                feetPoint.y -= _cc.center.y * 0.5f + _cc.height;
                int mask = player.groundLayers.value != 0 ? player.groundLayers.value : ~(1 << player.gameObject.layer);
                if (Physics.Raycast(feetPoint, Vector3.down, deltaY + 0.25f, mask, QueryTriggerInteraction.Ignore))
                {
                    shouldShiftTransform = true;
                }
            }

            if (shouldShiftTransform && Mathf.Abs(deltaY) > 0.00001f)
            {
                player.transform.position += new Vector3(0f, deltaY, 0f);
            }

            _cc.height = newHeight;
            _cc.center = new Vector3(_standCenter.x, newCenterY, _standCenter.z);

            //resize bullet hitbox (CustomCollider) so bullets pass over the crouched player
            if (_customCollider != null)
            {
                if (_customCollider is CapsuleCollider cap)
                {
                    cap.height = Mathf.Max(cap.radius * 2f, _origCapHeight * actualScale);
                    cap.center = new Vector3(_origCapCenter.x, _origCapCenter.y * actualScale, _origCapCenter.z);
                }
                else if (_customCollider is BoxCollider box)
                {
                    box.size = new Vector3(_origBoxSize.x, Mathf.Max(0.1f, _origBoxSize.y * actualScale), _origBoxSize.z);
                    box.center = new Vector3(_origBoxCenter.x, _origBoxCenter.y * actualScale, _origBoxCenter.z);
                }
                else if (_customCollider is SphereCollider sph)
                {
                    sph.radius = Mathf.Max(0.05f, _origSphereRadius * actualScale);
                    sph.center = new Vector3(_origSphereCenter.x, _origSphereCenter.y * actualScale, _origSphereCenter.z);
                }
                else if (_customColliderTransform != null)
                {
                    _customColliderTransform.localScale = new Vector3(
                        _origCustomLocalScale.x,
                        _origCustomLocalScale.y * actualScale,
                        _origCustomLocalScale.z);
                }
            }

            //resize secondary cylinder hitbox if present
            if (_exactChecker != null)
            {
                _exactChecker.exactHeight = _origExactHeight * actualScale;
                _exactChecker.centerY = _origExactCenterY * actualScale;
            }

            _lastAppliedScale = actualScale;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "UpdateMovement")]
    internal static class PlayerController_UpdateMovement_Patch
    {
        private static void Prefix(PlayerController __instance, out float __state)
        {
            __state = __instance.topSpeed;
            __instance.topSpeed *= CrouchMod.CurrentSpeedMultiplier;
        }

        private static void Postfix(PlayerController __instance, float __state)
        {
            __instance.topSpeed = __state;
        }
    }
}
