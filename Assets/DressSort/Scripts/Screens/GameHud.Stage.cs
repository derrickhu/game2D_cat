using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GameHud
    {
        Image stand;
        readonly Image[] progress = new Image[MaxHangers];

        public void SetProgress(int solved, int total)
        {
            for (int i = 0; i < progress.Length; i++)
            {
                var dot = progress[i];
                dot.gameObject.SetActive(i < total);
                if (i >= total) continue;
                dot.rectTransform.anchoredPosition = new Vector2((i - (total - 1) * .5f) * 31f, -111f);
                dot.color = i < solved ? new Color32(150, 243, 98, 255) : new Color32(219, 215, 255, 103);
            }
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
            backdrop = UiKit.Backdrop(transform, Ui3DKits.GetSprite("stage_bg"));
            tray = UiKit.Backdrop(transform, Ui3DKits.GetSprite("stage_well"));
            rod = UiKit.Icon(transform, "Rail", Ui3DKits.GetSprite("atelier_rail"),
                new Vector2(.5f, 1f), Vector2.zero, new Vector2(1010, 52));
            rod.preserveAspect = false;
            boardRoot = UiKit.Stretch(transform, "Board");
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Pin_" + i, Ui3DKits.GetSprite("atelier_hanger"),
                    new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 49f);
                hangers[i].gameObject.SetActive(false);
            }
            stand = UiKit.Icon(boardRoot, "Stand", Ui3DKits.GetSprite("stage_stand"),
                new Vector2(.5f, 0f), Vector2.zero, new Vector2(298f, 74.5f));
            var shade = UiKit.Icon(stand.transform, "Contact", Ui3DKits.GetSprite("stage_shade"),
                Vector2.one * .5f, new Vector2(0f, 8f), new Vector2(238f, 52f));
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
            tray.rectTransform.offsetMin = new Vector2(21f, bottom + StageLayout.DockTop);
            tray.rectTransform.offsetMax = new Vector2(-21f, -top - stage.RailY + 12f);
            rod.rectTransform.anchoredPosition = new Vector2(0f, -top - stage.RailY);
            for (int i = 0; i < hangers.Length; i++)
            {
                hangers[i].gameObject.SetActive(i < stage.Columns);
                float width = Mathf.Min(stage.Pitch * .94f, 157);
                hangers[i].preserveAspect = false;
                hangers[i].rectTransform.sizeDelta = new Vector2(width, 111);
                hangers[i].rectTransform.anchoredPosition = new Vector2(stage.X(i), -stage.RailY - 36);
                hangers[i].rectTransform.localScale = Vector3.one;
            }
            holdSlot.anchoredPosition = new Vector2(0f, stage.HoldY);
            stand.rectTransform.anchoredPosition = new Vector2(0f, stage.HoldY - stage.HeldSize * .39f);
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
                progress[i] = UiKit.Icon(topBar, "Progress_" + i, UiKit.Circle, anchor, Vector2.zero, Vector2.one * 16f);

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
