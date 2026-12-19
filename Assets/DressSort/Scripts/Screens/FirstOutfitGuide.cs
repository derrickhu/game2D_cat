using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>跟随实际按钮和衣架的镂空指引。只放行触摸，绝不代点或改动奖励。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FirstOutfitGuide : MaskableGraphic
    {
        static readonly Vector2 Center = Vector2.one * .5f;
        readonly Vector3[] corners = new Vector3[4];
        RectTransform target, pause, hand, card;
        Text title, detail, count;
        ScrollRect scroll;
        bool wasVertical;
        Rect focus;
        public RectTransform ShadePanel { private get; set; }
        float shadeTop;
        bool lane, above;
        float start;

        public static FirstOutfitGuide Create(RectTransform root, System.Action skip = null,
            ScrollRect scroll = null, RectTransform pause = null)
        {
            var layer = UiKit.Stretch(root, "FirstOutfitGuide");
            var view = layer.gameObject.AddComponent<FirstOutfitGuide>();
            view.hand = UiKit.Icon(layer, "Tap", Ui3DKits.GetSprite("first_hand"), Center,
                Vector2.zero, new Vector2(144, 171)).rectTransform;
            view.hand.pivot = new Vector2(.38f, .875f);
            view.raycastTarget = skip != null;
            if (skip == null) return view; // 结算页只提示主按钮，保留其他选择。
            view.pause = pause;
            view.scroll = scroll;
            if (scroll != null)
            {
                view.wasVertical = scroll.vertical;
                scroll.StopMovement();
                scroll.vertical = false;
            }

            var card = UiKit.Slice(layer, "KittenTip", Ui3DKits.GetSprite("atelier_card"), Center,
                Vector2.zero, new Vector2(910, 202), Color.white);
            view.card = card.rectTransform;
            Ui3DKits.AddSoftShadow(card, Vector2.down * 8);
            UiKit.Icon(view.card, "Kitten", Ui3DKits.GetSprite("lobby_cat"), Center,
                new Vector2(-363, 12), new Vector2(170, 166));
            view.title = Ui3DKits.MakeText(view.card, "Title", "", Center, new Vector2(37, 39),
                new Vector2(610, 68), 44, new Color32(189, 40, 96, 255), TextAnchor.MiddleLeft);
            view.detail = Ui3DKits.MakeText(view.card, "Detail", "", Center, new Vector2(82, -30),
                new Vector2(700, 62), 35, new Color32(41, 57, 120, 255), TextAnchor.MiddleLeft);
            view.count = Ui3DKits.MakeText(view.card, "Move", "", Center, new Vector2(162, 39),
                new Vector2(104, 65), 33, new Color32(106, 99, 165, 255));
            Ui3DKits.MakeJellyButton(view.card, "SkipGuide", "soft_bar_slate", "跳过引导",
                Center, new Vector2(325, 40), new Vector2(201, 74), 31, Color.white, onClick: () => skip());
            return view;
        }

        public void Point(RectTransform button, string heading = "", string text = "", int move = 0, int total = 0)
        {
            target = button;
            start = Time.unscaledTime;
            lane = total > 0;
            if (card == null) return;
            title.text = heading;
            detail.text = text;
            count.text = lane ? move + "/" + total : "";
        }

        public void Close()
        {
            if (scroll != null) scroll.vertical = wasVertical;
            gameObject.SetActive(false);
            UiKit.Discard(this);
        }

        public override bool Raycast(Vector2 sp, Camera cam)
        {
            return target != null && target.gameObject.activeInHierarchy
                && !RectTransformUtility.RectangleContainsScreenPoint(target, sp, cam)
                && (pause == null || !RectTransformUtility.RectangleContainsScreenPoint(pause, sp, cam))
                && base.Raycast(sp, cam);
        }

        void LateUpdate()
        {
            if (target == null || !target.gameObject.activeInHierarchy) { Close(); return; }
            target.GetWorldCorners(corners);
            Vector2 lo = rectTransform.InverseTransformPoint(corners[0]);
            Vector2 hi = rectTransform.InverseTransformPoint(corners[2]);
            var bounds = rectTransform.rect;
            float scale = Mathf.Min(1, bounds.width / 990f);
            if (card != null)
            {
                card.localScale = Vector3.one * scale;
                above = lo.y - bounds.yMin < 314 * scale;
                float y = above ? hi.y + 189 * scale : lo.y - (lane ? 192 : 205) * scale;
                card.anchoredPosition = new Vector2(0, y);
                Vector2 pad = Vector2.one * (above ? -8 : lane ? -5 : 10) * scale;
                var hole = new Rect(lo - pad, hi - lo + pad * 2);
                // Only constrain the dimming mesh. The input guard stays full screen.
                float top = bounds.yMax * 1.04f;
                if (ShadePanel != null)
                {
                    ShadePanel.GetWorldCorners(corners);
                    top = Mathf.Max(hole.yMax + 23f, rectTransform.InverseTransformPoint(corners[1]).y);
                }
                if (hole != focus || !Mathf.Approximately(top, shadeTop))
                {
                    focus = hole;
                    shadeTop = top;
                    SetVerticesDirty();
                }
            }

            // 按钮缩放入场时等待露出，手腕朝安全区内侧，不能遮住下一排操作。
            bool visible = hi.x - lo.x > 90;
            if (hand.gameObject.activeSelf != visible) hand.gameObject.SetActive(visible);
            float tap = .5f - .5f * Mathf.Cos((Time.unscaledTime - start) * 6.8f);
            float angle = above || card == null ? 111 : lane ? 26 : 46;
            var rotation = Quaternion.Euler(0, 0, angle);
            Vector2 point = new Vector2(Mathf.Lerp(lo.x, hi.x, lane ? .74f : .88f),
                Mathf.Lerp(lo.y, hi.y, lane ? .46f : .44f));
            point.x = Mathf.Min(point.x, bounds.xMax - 143 * scale);
            hand.anchoredPosition = point + (Vector2)(rotation * Vector3.down) * (tap * 21 * scale);
            hand.localRotation = rotation;
            hand.localScale = Vector3.one * (scale * (.88f + .12f * tap));
        }

        // 用一张网格同时画遮罩、圆角描边和柔光，不需要截屏、临时贴图或全屏模糊。
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (card == null || focus.width <= 0 || focus.height <= 0) return;
            var bounds = rectTransform.rect;
            var shade = new Color32(25, 25, 80, lane ? (byte)78 : (byte)58);
            var upperShade = shade;
            if (ShadePanel != null || (scroll != null && focus.center.y < 0)) upperShade.a = 0;
            float radius = Mathf.Min(51, Mathf.Min(focus.width, focus.height) * .48f);
            const int segments = 10, stride = 5;
            for (int i = 0; i < 4; i++)
            {
                var outer = new Vector2((i == 0 || i == 3 ? bounds.xMax : bounds.xMin) * 1.04f,
                    i < 2 ? shadeTop : bounds.yMin * 1.04f);
                var corner = focus.center + Vector2.Scale((focus.size * .5f - Vector2.one * radius),
                    new Vector2(i == 0 || i == 3 ? 1 : -1, i < 2 ? 1 : -1));
                for (int j = 0; j <= segments; j++)
                {
                    float angle = (i + j / (float)segments) * Mathf.PI * .5f;
                    var edge = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    mesh.AddVert(corner + edge * radius, new Color32(255, 253, 214, 255), Vector2.zero);
                    mesh.AddVert(corner + edge * (radius + 5), new Color32(255, 244, 144, 255), Vector2.zero);
                    mesh.AddVert(corner + edge * (radius + 9), new Color32(255, 164, 44, 255), Vector2.zero);
                    mesh.AddVert(corner + edge * (radius + 23), shade, Vector2.zero);
                    mesh.AddVert(outer, i < 2 ? upperShade : shade, Vector2.zero);
                }
            }
            for (int i = 0; i < mesh.currentVertCount; i += stride)
            {
                int next = (i + stride) % mesh.currentVertCount;
                for (int j = 0; j < stride - 1; j++)
                {
                    mesh.AddTriangle(i + j, next + j, next + j + 1);
                    mesh.AddTriangle(i + j, next + j + 1, i + j + 1);
                }
            }
        }
    }
}
