using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.UI.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>只在显式无头发行探针中点现役菜单；不收集桌面输入。</summary>
    public sealed class LocalDuelMenuProbe : MonoBehaviour
    {
        readonly List<RaycastResult> _hits = new();
        bool _failed;
        string _whyClick;

        [Preserve, GameBootstrap(GameBootstrapPhase.Initialize, order: 90)]
        static void Install()
        {
            if (!LocalDuel.IsMenuProbe) return;
            var loader = SceneLoader.Instance;
            if (loader == null)
            {
                Debug.LogError("[LocalDuelMenu] failure=missing-scene-loader");
                Application.Quit(44);
                return;
            }
            loader.gameObject.AddComponent<LocalDuelMenuProbe>();
        }

        IEnumerator Start()
        {
            if (!LocalDuel.IsMenuProbe || !LocalDuel.TryGet(out var key, out var level)) yield break;
            Debug.Log($"[LocalDuelMenu] start target={level} output={LocalDuel.Folder(key)}");
            yield return Wait(() => At(SceneNames.MainMenu, 0), "start menu/history=0");
            if (_failed) yield break;
            if (PendingLevel.TryGetPending(out var preloaded))
            {
                Fail("launch flag preset a map before clicking rows: " + preloaded);
                yield break;
            }
            yield return Click(() => Named("BattleButton"), "main.BattleButton");
            if (_failed) yield break;
            yield return Wait(() => At(SceneNames.LevelSelect, 1), "level list/history=1");
            if (_failed) yield break;
            yield return Click(() => Named("FreeBattle" + level), "list.FreeBattle" + level, scroll: true);
            if (_failed) yield break;
            yield return Wait(() => At(SceneNames.Battle, 2) &&
                FindObjectOfType<BattleController>() is BattleController battle && battle.LevelNumber == level,
                "battle from highlighted row/history=2");
            if (_failed) yield break;

            // 本局首发、真实 CPU 和结算仍由原有 Windows 探针完成。
            yield return Wait(() => LocalDuelTrace.MenuProbeBattlePassed, "first shot, CPU and match result", 125f);
            if (_failed) yield break;
            yield return Click(() => Named("SettlementBackButton"), "battle.SettlementBackButton");
            if (_failed) yield break;
            yield return Wait(() => At(SceneNames.LevelSelect, 1), "settlement returned to level list/history=1");
            if (_failed) yield break;
            yield return Click(() => FindObjectOfType<LevelSelectController>()?.MenuProbeBackButton, "list.Back");
            if (_failed) yield break;
            yield return Wait(() => At(SceneNames.MainMenu, 0), "level list returned to main menu/history=0");
            if (_failed) yield break;
            Debug.Log($"[LocalDuelMenu] success=true target={level} history=0");
            Application.Quit(0);
        }

        static bool At(string scene, int depth)
        {
            var loader = SceneLoader.Instance;
            return loader != null && !loader.IsLoading && loader.StackDepth == depth &&
                SceneManager.GetActiveScene().name == scene;
        }

        IEnumerator Wait(Func<bool> condition, string stage, float seconds = 15f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (condition())
                {
                    Debug.Log("[LocalDuelMenu] verified " + stage);
                    yield break;
                }
                yield return null;
            }
            Fail("timeout: " + stage);
        }

        static Button Named(string name) => GameObject.Find(name)?.GetComponent<Button>();

        IEnumerator Click(Func<Button> target, string step, bool scroll = false)
        {
            float end = Time.realtimeSinceStartup + 12f;
            bool scrolled = false;
            _whyClick = "button unavailable";
            while (Time.realtimeSinceStartup < end)
            {
                Button b = target();
                if (b != null && b.isActiveAndEnabled && b.IsInteractable())
                {
                    Canvas.ForceUpdateCanvases();
                    if (scroll && !scrolled)
                    {
                        var view = b.GetComponentInParent<AseView>();
                        var viewport = view != null ? view.Viewport : null;
                        if (viewport == null)
                        {
                            Fail("missing scroll viewport for " + step);
                            yield break;
                        }
                        var r = (RectTransform)b.transform;
                        float rowY = viewport.InverseTransformPoint(r.TransformPoint(r.rect.center)).y;
                        var initial = view.ViewScroll;
                        view.SetViewScroll(initial + new Vector2Int(0, Mathf.RoundToInt(viewport.rect.center.y - rowY)));
                        Debug.Log($"[LocalDuelMenu] scroll {step} = {initial.y}->{view.ViewScroll.y}");
                        scrolled = true;
                        yield return null; // 等真实遮罩和 GraphicRaycaster 更新。
                        continue;
                    }
                    if (RaycastClick(b))
                    {
                        Debug.Log("[LocalDuelMenu] clicked " + step);
                        yield break;
                    }
                }
                yield return null;
            }
            Fail($"cannot click {step}: {_whyClick}");
        }

        bool RaycastClick(Button button)
        {
            var r = (RectTransform)button.transform;
            var canvas = r.GetComponentInParent<Canvas>();
            if (canvas == null || EventSystem.current == null)
            {
                _whyClick = "missing Canvas or EventSystem";
                return false;
            }
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(cam, r.TransformPoint(r.rect.center));
            var ev = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left, position = center, pressPosition = center,
                eligibleForClick = true
            };
            _hits.Clear();
            EventSystem.current.RaycastAll(ev, _hits);
            if (_hits.Count == 0 || ExecuteEvents.GetEventHandler<IPointerClickHandler>(_hits[0].gameObject) != button.gameObject)
            {
                _whyClick = $"at {center}, top hit=" + (_hits.Count == 0 ? "<none>" : _hits[0].gameObject.name);
                return false;
            }
            ev.pointerCurrentRaycast = ev.pointerPressRaycast = _hits[0];
            var hit = _hits[0].gameObject;
            ev.pointerPress = ExecuteEvents.ExecuteHierarchy(hit, ev, ExecuteEvents.pointerDownHandler);
            if (ev.pointerPress == null) ev.pointerPress = button.gameObject;
            if (ev.pointerPress != button.gameObject)
            {
                _whyClick = "press captured by " + ev.pointerPress.name;
                return false;
            }
            ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerUpHandler);
            return ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerClickHandler);
        }

        void Fail(string error)
        {
            _failed = true;
            var loader = SceneLoader.Instance;
            Debug.LogError($"[LocalDuelMenu] failure={error}; scene={SceneManager.GetActiveScene().name}; " +
                $"history={loader?.StackDepth}; loading={loader?.IsLoading}");
            Application.Quit(44);
        }
    }
}
