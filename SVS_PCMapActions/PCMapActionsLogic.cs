#nullable enable
using System;
using Manager;
using SV;
using UnityEngine;

namespace SVS_PCMapActions
{
    /// <summary>
    /// HUD component attached to SimulationUICtrl. It owns the UI helper and the
    /// map-action lifecycle.
    /// </summary>
    public class PCMapActionsLogic(IntPtr handle) : MonoBehaviour(handle)
    {
        private SimulationUICtrl? _ui;
        private PCMapActionsUI? _hud;
        private float _nextTryAt;
        private bool _updateFailureLogged;

        private void Update()
        {
            try
            {
                MapActionMessage.Tick();

                if (_hud == null)
                {
                    TryDecorate();
                    return;
                }

                _hud.Tick();
                MasturbationAction.Tick();
            }
            catch (Exception ex)
            {
                if (!_updateFailureLogged)
                {
                    _updateFailureLogged = true;
                    Plugin.Warn($"[UI] Update failed: {ex}");
                }
                _nextTryAt = Time.unscaledTime + 2f;
            }
        }

        private void TryDecorate()
        {
            if (_ui == null)
            {
                _ui = GetComponent<SimulationUICtrl>();
                if (_ui == null) _ui = SimulationManager.Instance?.UISimCtrl;
                if (_ui == null) return;
                _nextTryAt = Time.unscaledTime + 0.25f;
                return;
            }

            if (Time.unscaledTime < _nextTryAt) return;
            if (!ReadyForDecoration())
            {
                _nextTryAt = Time.unscaledTime + 0.5f;
                return;
            }

            PCMapActionsUI hud = new PCMapActionsUI(_ui);
            if (!hud.Attach())
            {
                hud.Destroy();
                _nextTryAt = Time.unscaledTime + 0.5f;
                return;
            }

            _hud = hud;
            Plugin.Info("[UI] PC map action menu attached.");
        }

        private bool ReadyForDecoration()
        {
            return _ui != null && gameObject.activeInHierarchy &&
                   _ui._btnEveryone != null && _ui._btnEveryone.transform.parent != null;
        }

        private void OnDisable()
        {
            MasturbationAction.Stop(true);
            _hud?.Hide();
        }

        private void OnDestroy()
        {
            MasturbationAction.Stop(true);
            _hud?.Destroy();
            _hud = null;
            MapActionMessage.Destroy();
        }
    }
}
