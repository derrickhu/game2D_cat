using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GameHud
    {
        Image stand, wellMask;
        readonly Image[] progress = new Image[MaxHangers];

        public void SetProgress(int solved, int total)
        {
            for (int i = 0; i < progress.Length; i++)
            {
                var dot = progress[i];
                if (i >= solved) dot.rectTransform.localScale = Vector3.one;
                dot.gameObject.SetActive(i < total);
                if (i >= total) continue;
                dot.rectTransform.anchoredPosition = new Vector2((i - (total - 1) * .5f) * 36f, -112f);
                bool lit = i < solved;
                if (lit && dot.color.a < .9f && Application.isPlaying && isActiveAndEnabled)
                    StartCoroutine(PulseButton(dot.rectTransform));
                dot.color = lit ? Color.white : new Color32(210, 210, 255, 145);
            }
        }

        static System.Collections.IEnumerator PulseButton(RectTransform target)
        {
            for (float t = 0; t < 1; t += Time.deltaTime / .26f)
            {
                target.localScale = Vector3.one * (1 + .46f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            target.localScale = Vector3.one;
        }

        static void Skin(Image target, string key)
        {
            target.type = Image.Type.Simple;
            target.preserveAspect = false;
            target.sprite = Ui3DKits.GetSprite(key);
            target.color = Color.white;
        }

        void BuildStage()
        {
            backdrop = UiKit.Backdrop(transform, Ui3DKits.GetSprite("berry_bg"));
            wellMask = UiKit.Backdrop(transform, UiKit.Rounded);
            wellMask.type = Image.Type.Sliced;
            wellMask.pixelsPerUnitMultiplier = .29f;
            wellMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            tray = UiKit.Backdrop(wellMask.transform, Ui3DKits.GetSprite("berry_well"));
            rod = UiKit.Icon(transform, "Rail", Ui3DKits.GetSprite("atelier_rail"),
                new Vector2(.5f, 1f), Vector2.zero, new Vector2(1000, 39));
            rod.color = new Color(1f, .94f, .87f, .86f);
            rod.preserveAspect = false;
            boardRoot = UiKit.Stretch(transform, "Board");
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Pin_" + i, Ui3DKits.GetSprite("berry_hanger"),
                    new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 49f);
                hangers[i].gameObject.SetActive(false);
            }
            stand = UiKit.Icon(boardRoot, "Stand", Ui3DKits.GetSprite("berry_stand"),
                new Vector2(.5f, 0f), Vector2.zero, new Vector2(306f, 99f));
            stand.preserveAspect = false;
            var shade = UiKit.Icon(stand.transform, "Contact", Ui3DKits.GetSprite("stage_shade"),
                Vector2.one * .5f, new Vector2(0f, 13f), new Vector2(238f, 52f));
            shade.preserveAspect = false;
            holdSlot = UiKit.Rect(boardRoot, "Hold", new Vector2(.5f, 0f), Vector2.zero,
                new Vector2(250f, 250f));
        }

        public void SetStageLayout(StageLayout stage)
        {
            if (Use3DBoardChrome) return;
            float top = ScreenFit.TopPad;
            float bottom = ScreenFit.BottomPad;
            boardRoot.offsetMin = new Vector2(0f, bottom);
            boardRoot.offsetMax = new Vector2(0f, -top);
            wellMask.rectTransform.offsetMin = new Vector2(10f, bottom + StageLayout.DockTop - 8f);
            wellMask.rectTransform.offsetMax = new Vector2(-10f, -top - stage.RailY + 39f);
            rod.rectTransform.anchoredPosition = new Vector2(0f, -top - stage.RailY);
            for (int i = 0; i < hangers.Length; i++)
            {
                hangers[i].gameObject.SetActive(i < stage.Columns);
                float width = Mathf.Min(stage.Pitch * .73f, 118);
                hangers[i].preserveAspect = false;
                hangers[i].rectTransform.sizeDelta = new Vector2(width, 100);
                hangers[i].rectTransform.anchoredPosition = new Vector2(stage.X(i), -stage.RailY - 34);
                hangers[i].rectTransform.localScale = Vector3.one;
            }
            holdSlot.anchoredPosition = new Vector2(0f, stage.HoldY);
            stand.rectTransform.anchoredPosition = new Vector2(0f, stage.HoldY - stage.HeldSize * .40f);
            hookSlot.anchoredPosition = new Vector2(317f, stage.HoldY - 4f);
            ApplyResponsiveDockLayout();
        }

        void BuildTopBar(GameDatabase db)
        {
            topBar = UiKit.Stretch(transform, "TopBar");
            var anchor = new Vector2(.5f, 1f);
            gear = UiKit.Icon(topBar, "Gear", Ui3DKits.GetSprite("soft_blue"), anchor,
                new Vector2(-436f, -69f), new Vector2(120f, 120f));
            gear.raycastTarget = true;
            UiKit.Icon(gear.transform, "PauseIcon", Ui3DKits.GetSprite("soft_pause_icon"),
                Vector2.one * .5f, new Vector2(0, 4), Vector2.one * 86f);
            MakeHit(gear);
            Ui3DPressSquish.Attach(gear, .92f);

            levelLabel = UiKit.Label(topBar, "Level", "", anchor, new Vector2(0f, -55f),
                new Vector2(406f, 86f), 62, Color.white);
            var edge = levelLabel.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color32(37, 25, 72, 255);
            edge.effectDistance = new Vector2(3, -3);
            var shadow = levelLabel.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color32(18, 23, 55, 240);
            shadow.effectDistance = new Vector2(0f, -5f);

            for (int i = 0; i < progress.Length; i++)
                progress[i] = UiKit.Icon(topBar, "Progress_" + i, Ui3DKits.GetSprite("berry_button"), anchor, Vector2.zero, Vector2.one * 26f);

            stepsPlate = UiKit.Icon(topBar, "Steps", Ui3DKits.GetSprite("soft_counter"),
                anchor, new Vector2(351f, -70f), new Vector2(298f, 115f));
            stepsPlate.preserveAspect = false;
            movesLabel = UiKit.Label(stepsPlate.transform, "Moves", "", Vector2.one * .5f,
                new Vector2(0, 6), new Vector2(252f, 78f), 44, Color.white);
            movesLabel.resizeTextForBestFit = true;
            movesLabel.resizeTextMinSize = 28;
            movesLabel.resizeTextMaxSize = 44;
            Ui3DKits.AddSoftShadow(movesLabel, new Vector2(0, -4), new Color32(29, 15, 68, 200));
            EnsureStepsAd(db);
        }
    }
}
