using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.Visual;
using TMPro;
using UnityEngine;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        // 伤害跟随活棋子抬升，出局时留在接触点。同一棋子的连击合计，不同棋子错行。
        sealed class Mark
        {
            public RectTransform Root;
            public CanvasGroup Opacity;
            public readonly TextMeshProUGUI[] Faces = new TextMeshProUGUI[6];
            public Vector3 At;
            public BattleUnitView Unit;
            public float Age, Side;
            public int Damage;
            public string Result;
            public bool Drawn, Over;
            public void SetCaption(string caption)
            {
                for (int i = 0; i < Faces.Length; i++) Faces[i].text = caption;
            }
        }

        readonly Dictionary<int, Mark> _markByCrew = new Dictionary<int, Mark>();
        readonly List<Mark> _shown = new List<Mark>();
        readonly List<Vector2> _slots = new List<Vector2>();
        static readonly Vector2[] InkSteps =
        {
            new Vector2(0, -2), Vector2.left, Vector2.right, Vector2.up, Vector2.down, Vector2.zero
        };
        Camera _worldView;
        bool _settling;

        Mark CreateMark(int id)
        {
            var m = new Mark { Root = UiKit.CreateRect("Contact_" + id, _canvasRect) };
            m.Root.anchorMin = m.Root.anchorMax = Vector2.zero;
            m.Root.sizeDelta = new Vector2(92, 26);
            m.Opacity = m.Root.gameObject.AddComponent<CanvasGroup>();
            m.Opacity.blocksRaycasts = false;
            m.Opacity.interactable = false;
            for (int i = 0; i < m.Faces.Length; i++)
            {
                m.Faces[i] = UiKit.CreateText("Ink" + i, m.Root, "", UiSkin.Font.Display,
                    TextAlignmentOptions.Center, new Color32(27, 19, 36, 255), null, wrap: false);
                UiKit.Stretch(m.Faces[i].rectTransform);
                m.Faces[i].rectTransform.anchoredPosition += InkSteps[i];
            }
            _markByCrew[id] = m;
            return m;
        }

        void MarkImpact(int team, int id, float damage, bool outOfPlay)
        {
            if (_canvasRect == null || _settling || (!outOfPlay && damage <= 0)) return;
            var side = BattleApi.Team(team);
            for (int i = 0; i < side.UnitCount; i++)
            {
                var unit = side.UnitAt(i);
                if (!unit.IsValid || unit.CrewId != id) continue;
                if (!_markByCrew.TryGetValue(id, out Mark m)) m = CreateMark(id);
                if (!m.Drawn)
                {
                    m.Drawn = true;
                    m.Root.gameObject.SetActive(true);
                    _shown.Add(m);
                    m.Damage = 0;
                    m.Side = 0;
                    m.Over = false;
                }
                if (m.Age > .32f) m.Damage = 0;
                m.Damage += Mathf.Min(unit.MaxHealth, Mathf.RoundToInt(damage));
                m.Result = outOfPlay ? unit.Fell ? "坠落" : "出局" : null;
                m.Age = 0;
                m.Unit = unit;
                m.At = unit.Position + Vector3.up * (unit.Fell ? 1.55f : 2.18f);
                m.Faces[5].color = damage >= 40 || outOfPlay
                    ? new Color32(255, 205, 74, 255) : new Color32(255, 248, 216, 255);
                m.SetCaption(m.Damage > 0 ? "-" + m.Damage : m.Result);
                return;
            }
        }

        void LateUpdate()
        {
            if (_shown.Count == 0 || _canvasRect == null) return;
            if (_worldView == null) _worldView = Camera.main;
            if (_worldView == null) return;
            _slots.Clear();
            Vector2 size = _canvasRect.rect.size;
            for (int i = _shown.Count - 1; i >= 0; i--)
            {
                var m = _shown[i];
                m.Age += Time.deltaTime;
                float life = m.Result == null ? .88f : 1.08f;
                if (m.Age >= life)
                {
                    m.Root.gameObject.SetActive(false);
                    m.Drawn = false;
                    _shown.RemoveAt(i);
                    continue;
                }
                if (!m.Over && m.Result != null && m.Age >= .32f)
                {
                    m.Over = true;
                    m.SetCaption(m.Result);
                }

                if (m.Result == null && m.Unit.IsValid)
                    m.At = m.Unit.Position + Vector3.up * 2.18f;
                Vector3 at = _worldView.WorldToViewportPoint(m.At);
                if (at.z <= 0 || at.x < -.08f || at.x > 1.08f || at.y < -.08f || at.y > 1.08f)
                {
                    m.Opacity.alpha = 0;
                    continue;
                }
                float progress = m.Age / life;
                float hop = 16f + 24f * (1f - Mathf.Pow(1f - progress, 3f));
                float x = Mathf.Clamp(Mathf.Round(at.x * size.x), 26f, size.x - 26f);
                float ceiling = size.y - 15f;
                if (Mathf.Abs(x - size.x * .5f) < Mathf.Min(size.x * .45f, 265f))
                    ceiling -= x >= size.x * .5f - 68f && x <= size.x * .5f + 68f ?
                        Mathf.Min(145f, size.y * .3f) : 64f;
                // 击飞到地图窗正下方时，数字让开头顶和血条，不向下挤进棋子。
                float head = at.y * size.y;
                if (m.Result == null && m.Side == 0 && head + 22f > ceiling)
                    m.Side = x < size.x * .5f ? -39f : 39f;
                x = Mathf.Clamp(x + m.Side, 26f, size.x - 26f);
                float y = Mathf.Clamp(Mathf.Round(head + hop), 25f, ceiling);
                for (int j = 0; j < _slots.Count; j++)
                {
                    var spot = _slots[j];
                    if (Mathf.Abs(x - spot.x) < 46 && Mathf.Abs(y - spot.y) < 21)
                    {
                        y = spot.y + 23 > ceiling ? spot.y - 23 : spot.y + 23;
                        x = Mathf.Clamp(x + (x < spot.x ? -13 : 13), 26, size.x - 26);
                    }
                }
                m.Root.anchoredPosition = new Vector2(x, y);
                _slots.Add(m.Root.anchoredPosition);
                float snap = Mathf.Max(0, 1 - m.Age / .14f);
                m.Root.localScale = Vector3.one * (1f + .25f * snap * snap);
                m.Opacity.alpha = Mathf.Clamp01((life - m.Age) / .18f);
            }
        }

        IEnumerator SettleAfterExit(MatchFinishedPayload result)
        {
            // 结算数据在 MatchFinished 同步提交，延后的是会遮住最后一击的遮罩，不延后胜负。
            _settling = true;
            yield return new WaitForSeconds(CrewExitMotion.GateSeconds);
            if (isActiveAndEnabled) ShowSettlement(result);
        }
    }
}
