using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>驱动之外的纯构图规则；归一坐标以画面左下为原点，不依赖 Canvas 或像素倍率。</summary>
    public static class CameraComposition
    {
        // 当前顶部中轴的小图与回合牌随高度最多侵入四分之一；再给棋子头顶、名字和轻震留余地。
        public static readonly Rect ActionSafeArea = Rect.MinMaxRect(.19f, .23f, .81f, .72f);
        public static readonly Vector2 EstablishingAnchor = new Vector2(.5f, .48f);
        public static readonly Vector2 AirborneAnchor = new Vector2(.5f, .53f);

        public static bool IsSafe(Vector3 subject, Vector3 focus, Vector3 right, Vector3 up, Vector2 visible) =>
            ActionSafeArea.Contains(SubjectViewport(subject, focus, right, up, visible));

        static Vector2 SubjectViewport(Vector3 subject, Vector3 focus, Vector3 right, Vector3 up, Vector2 visible)
        {
            var relative = subject - focus;
            return new Vector2(.5f + Vector3.Dot(relative, right) / Mathf.Max(.01f, visible.x),
                               .5f + Vector3.Dot(relative, up) / Mathf.Max(.01f, visible.y));
        }

        /// <summary>受击人和前方余量尚在内框就持镜；不把一场击飞变成逐帧追肩。</summary>
        public static bool ReactionFits(Vector3 subject, Vector3 ahead, Vector3 focus,
            Vector3 right, Vector3 up, Vector2 visible)
        {
            Rect calm = Rect.MinMaxRect(.255f, .29f, .745f, .675f);
            return calm.Contains(SubjectViewport(subject, focus, right, up, visible)) &&
                   calm.Contains(SubjectViewport(ahead, focus, right, up, visible));
        }

        /// <summary>
        /// A sustained knockback advances the same shot instead of starting a new one at
        /// each screen edge. Short, readable recoil keeps the bank fixed. Correct the
        /// minimum motion needed for the current body and the space it is travelling into.
        /// </summary>
        public static Vector3 AdvanceReactionFocus(Vector3 focus, Vector3 origin, Vector3 previous,
            Vector3 subject, Vector3 half, Vector3 velocity, Vector3 right, Vector3 up, Vector2 visible,
            float gameSeconds)
        {
            Vector3 excursion = subject - origin;
            Vector2 plannedSpeed = new Vector2(Vector3.Dot(velocity, right), Vector3.Dot(velocity, up));
            // Smoothly enter the travelling shot once the pawn actually leaves its impact
            // area. Playable short hits don't pan merely because they were strong for one tick.
            float departure = Mathf.Clamp01((excursion.magnitude - .9f) / 2.4f);
            float momentum = Mathf.Clamp01((plannedSpeed.magnitude - 1.8f) / 5.5f);
            float follow = Ease(departure) * Ease(momentum);
            Vector3 observed = subject - previous;
            Vector3 step = Vector3.Lerp(observed, velocity * gameSeconds, .70f) * follow;
            Vector3 relative = subject - focus;
            float x = MoveAxis(right, visible.x, .28f, .72f, plannedSpeed.x);
            float y = MoveAxis(up, visible.y, .32f, .65f, plannedSpeed.y);

            // Orthographic depth doesn't affect the framing, but a long path parallel to
            // the camera may otherwise cross the near plane. Leave small bumps anchored.
            Vector3 normal = Vector3.Cross(right, up);
            float depth = Vector3.Dot(relative, normal);
            float depthMove = Mathf.Clamp(Vector3.Dot(observed, normal) * Ease(departure), depth - 12f, depth + 12f);
            return focus + right * x + up * y + normal * depthMove;

            float MoveAxis(Vector3 axis, float span, float lo, float hi, float speed)
            {
                float body = Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;
                float window = (hi - lo) * span;
                float radius = Mathf.Min(body + .12f, window * .44f);
                float room = Mathf.Max(0f, window - radius * 2f);
                float lead = Mathf.Clamp(speed * .15f, -room, room);
                float center = Vector3.Dot(relative, axis);
                float min = center + radius + Mathf.Max(0f, lead) - (hi - .5f) * span;
                float max = center - radius + Mathf.Min(0f, lead) - (lo - .5f) * span;
                return Mathf.Clamp(Vector3.Dot(step, axis), min, Mathf.Max(min, max));
            }

            static float Ease(float value) => value * value * (3f - 2f * value);
        }

        /// <summary>优先同框命中处；距离太远保留刚经过的方向，绝不为此拉成全图。</summary>
        public static Vector3? ReactionContext(Vector3 subject, Vector3 origin, Vector3 trail,
            Vector3 right, Vector3 up, Vector2 visible)
        {
            bool Fits(Vector3 p)
            {
                Vector3 delta = p - subject;
                return delta.sqrMagnitude > .6f * .6f &&
                    Mathf.Abs(Vector3.Dot(delta, right)) <= visible.x * (ActionSafeArea.width - .04f) &&
                    Mathf.Abs(Vector3.Dot(delta, up)) <= visible.y * (ActionSafeArea.height - .04f);
            }
            if (Fits(origin)) return origin;
            if (Fits(trail)) return trail;
            return null;
        }

        /// <summary>仅显式看敌棋：当前角度能读就不转。近处没有干净角度时，宁可保留原朝向。</summary>
        public static float NearestInspectionYaw(float yaw, System.Predicate<float> readable)
        {
            if (readable(yaw)) return yaw;
            // 一次点击有限采样，按绝对角差逐档扩展；普通帧不做射线。
            for (int turn = 4; turn <= 120; turn += 4)
            {
                if (readable(yaw + turn)) return yaw + turn;
                if (readable(yaw - turn)) return yaw - turn;
            }
            return yaw;
        }

        /// <summary>瞄准时向首个预计接触点让出四成距离；超远目标按可见幅面收住，保留出手棋。
        /// 两轴共用一个比例，故焦点始终在二者连线上，斜向远投不会因单轴越界改变方向。</summary>
        public static Vector3 AimFocus(Vector3 actor, Vector3 contact, Vector3 right, Vector3 up, Vector2 visible)
        {
            Vector3 delta = contact - actor;
            float x = Mathf.Abs(Vector3.Dot(delta, right)) / Mathf.Max(.01f, visible.x);
            float y = Mathf.Abs(Vector3.Dot(delta, up)) / Mathf.Max(.01f, visible.y);
            float span = Mathf.Max(x / .26f, y / .16f);
            return actor + delta / Mathf.Max(2.5f, span);
        }

        /// <summary>优先安放主角；只有两点能在安全区同框，才向次要点让出空间。不拉远镜头。</summary>
        public static Vector3 Frame(Vector3 primary, Vector3? secondary, Vector3 right, Vector3 up,
            Vector2 visible, Vector2 anchor)
        {
            Vector3 relative = secondary.GetValueOrDefault(primary) - primary;
            float width = Mathf.Max(.01f, visible.x);
            float height = Mathf.Max(.01f, visible.y);
            float x = -(anchor.x - .5f) * width;
            float y = -(anchor.y - .5f) * height;
            float otherX = Vector3.Dot(relative, right);
            float otherY = Vector3.Dot(relative, up);
            Rect safe = ActionSafeArea;
            const float guard = .002f; // 让成对构图落在闭区间内部，吸附或浮点误差不会擦边。
            if (Mathf.Abs(otherX) <= (safe.width - 2f * guard) * width &&
                Mathf.Abs(otherY) <= (safe.height - 2f * guard) * height)
            {
                x = FitAxis(x, otherX, width, safe.xMin + guard, safe.xMax - guard);
                y = FitAxis(y, otherY, height, safe.yMin + guard, safe.yMax - guard);
            }
            return primary + right * x + up * y;
        }

        static float FitAxis(float desired, float secondary, float span, float lo, float hi)
        {
            float minFocus = Mathf.Max(0f, secondary) - (hi - .5f) * span;
            float maxFocus = Mathf.Min(0f, secondary) - (lo - .5f) * span;
            return Mathf.Clamp(desired, minFocus, maxFocus);
        }

        // 首镜比单目标的保守安全区略宽，但避开 HUD 中轴和两侧底栏。
        public static readonly Rect OpeningSafeArea = Rect.MinMaxRect(.11f, .18f, .89f, .73f);
        public const float OpeningHeightLimit =
            PixelScaleContract.ReferenceVisibleMeters * CameraFraming.DefaultOrthoScaleMultiplier * 1.24f;

        public static float TransferOpticalScale(float currentScale, float previousArtMeters, float nextArtMeters)
        {
            return previousArtMeters > .01f && nextArtMeters > .01f
                ? Mathf.Max(1f, currentScale * previousArtMeters / nextArtMeters)
                : currentScale;
        }

        /// <summary>单位的视平面包围盒。含脚、头、头顶状态条，而不是只算单位世界坐标。</summary>
        public struct OpeningBounds
        {
            public Vector2 Min { get; private set; }
            public Vector2 Max { get; private set; }
            public int Count { get; private set; }

            public void AddPawn(Vector3 center, Vector3 half, Vector3 right, Vector3 up)
            {
                Vector2 projected = new Vector2(Vector3.Dot(center, right), Vector3.Dot(center, up));
                var ext = new Vector2(ProjectExtent(half, right) + .18f, ProjectExtent(half, up) + .14f);
                var lo = projected - ext;
                var hi = projected + ext + new Vector2(0f, .36f);
                if (Count++ == 0)
                {
                    Min = lo;
                    Max = hi;
                }
                else
                {
                    Min = Vector2.Min(Min, lo);
                    Max = Vector2.Max(Max, hi);
                }
            }

            static float ProjectExtent(Vector3 half, Vector3 axis)
            {
                return Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;
            }
        }

        /// <summary>只容许小幅拓宽普通镜头。放不下便拒绝整组解，交给局部构图，而不是越拉越远。</summary>
        public static bool TryOpeningFrame(Vector3 lead, in OpeningBounds group, Vector3 right, Vector3 up,
            Vector2 normalVisible, float maxVisibleHeight, out Vector3 focus, out float scale)
        {
            focus = lead;
            scale = 1f;
            if (group.Count == 0 || normalVisible.x <= .01f || normalVisible.y <= .01f)
                return false;

            Rect safe = OpeningSafeArea;
            // 视口再缩半个百分点，补偿吸附与受击前的轻微摆动。
            const float guard = .005f;
            Vector2 span = group.Max - group.Min;
            float need = Mathf.Max(span.x / ((safe.width - 2f * guard) * normalVisible.x),
                                   span.y / ((safe.height - 2f * guard) * normalVisible.y));
            if (need * normalVisible.y > Mathf.Max(normalVisible.y, maxVisibleHeight))
                return false;
            scale = Mathf.Max(1f, need);
            var visible = normalVisible * scale;
            var leadPlane = new Vector2(Vector3.Dot(lead, right), Vector3.Dot(lead, up));
            var center = (group.Min + group.Max) * .5f;
            // 出战双方为画面主角；仍稍向先手队员靠近，而不是选哪边画面就跳到哪边。
            Vector2 desired = Vector2.Lerp(center, leadPlane, .18f);
            Vector2 aim = desired - (safe.center - new Vector2(.5f, .5f)) * visible;
            aim.x = Mathf.Clamp(aim.x, group.Max.x - (safe.xMax - guard - .5f) * visible.x,
                group.Min.x - (safe.xMin + guard - .5f) * visible.x);
            aim.y = Mathf.Clamp(aim.y, group.Max.y - (safe.yMax - guard - .5f) * visible.y,
                group.Min.y - (safe.yMin + guard - .5f) * visible.y);
            focus += right * (aim.x - leadPlane.x) + up * (aim.y - leadPlane.y);
            return true;
        }

        /// <summary>短暂前视，因时间步抖动不能一次跳过数米；跟随本身仍由驱动平滑。</summary>
        public static Vector3 Anticipation(Vector3 velocity, bool pawn)
        {
            // 不追求预测落地；前视只是让弹体行进方向有余量，跳跃在顶点不抢镜。
            velocity.y *= pawn ? .5f : .6f;
            return Vector3.ClampMagnitude(velocity * (pawn ? .12f : .09f), pawn ? 1.5f : 2.0f);
        }

        public static bool HasManualMotion(bool allowKeys, float horizontal, float vertical, in BattleIntentFrame intent)
        {
            return (allowKeys && (Mathf.Abs(horizontal) >= .01f || Mathf.Abs(vertical) >= .01f)) ||
                (intent.OrbitDragHeld && Mathf.Abs(intent.LookYawDelta) > .01f) ||
                (intent.MiddleDragHeld && intent.MiddlePanDelta.sqrMagnitude >= .01f) ||
                Mathf.Abs(intent.ZoomDelta) > .01f;
        }

        /// <summary>自动镜头结束后，最后的移动/变焦属于玩家；显式居中或新行动边界释放。</summary>
        public struct Ownership
        {
            public bool IsManual { get; private set; }

            public bool TakeManual()
            {
                if (IsManual) return false;
                IsManual = true;
                return true;
            }

            public void ResumeDirection() => IsManual = false;
        }

        public enum Impact { None, Blast, Hit, Exit, FinalExit }

        /// <summary>连锁不逐点追；更重要的事件替换主焦，较弱或同权事件只补上下文。</summary>
        public struct ImpactBeat
        {
            public Impact Priority { get; private set; }
            public Vector3 Subject { get; private set; }
            public Vector3? Context { get; private set; }
            public float End { get; private set; }
            float _begin;

            public bool IsActive(float time) => Priority != Impact.None && time < End;

            /// <returns>这次事件是否拥有主焦（用来绑定受击/出局角色）。</returns>
            public bool Add(Vector3 point, Impact priority, float time, float dwell)
            {
                if (priority == Impact.None) return false;
                if (!IsActive(time))
                {
                    Priority = priority;
                    Subject = point;
                    Context = null;
                    _begin = time;
                    End = time + dwell;
                    return true;
                }

                if (priority > Priority)
                {
                    Context = Subject;
                    Subject = point;
                    Priority = priority;
                    // 出局比连击停留更久，从出局时刻计，不会被此前连续命中耗尽。
                    _begin = time;
                    End = time + dwell;
                    return true;
                }

                if ((point - Subject).sqrMagnitude <= 8f * 8f)
                {
                    if ((point - Subject).sqrMagnitude > .01f)
                        Context = point;
                    End = Mathf.Min(_begin + 1.25f, Mathf.Max(End, time + dwell));
                }
                return false;
            }
        }
    }
}
