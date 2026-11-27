using System.IO;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 按当前关卡页布局写出预制，之后改排版以预制为准。
    /// </summary>
    public static class GamePrefabBuilder
    {
        const string PrefabDir = "Assets/DressSort/Prefabs/Game";
        const string ResourcePrefab = "Assets/DressSort/Resources/Prefabs/GameScreen.prefab";
        const string DatabasePath = "Assets/DressSort/Data/GameDatabase.asset";

        [InitializeOnLoadMethod]
        static void AutoRebuildWhenSolvedArtArrives()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                if (Load("Ui/Game/lane_solved") == null || Load("Ui/Game/check_solved") == null)
                    return;

                var database = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
                BindGameSprites(database);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ResourcePrefab);
                var hud = prefab != null ? prefab.GetComponent<GameHud>() : null;
                if (hud != null && hud.laneSolved != null && hud.checkSolved != null)
                    return;
                Rebuild();
            };
        }

        [MenuItem("一裙又一裙/重建关卡预制", priority = 6)]
        public static void Rebuild()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "DressSort/Prefabs/Game"));
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "DressSort/Resources/Prefabs"));

            var database = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
            BindGameSprites(database);
            UiKit.Skin = database;

            var root = new GameObject("GameScreenRoot", typeof(RectTransform));
            var hud = GameHud.Assemble((RectTransform)root.transform, database);
            hud.gameObject.name = "GameScreen";

            PrefabUtility.SaveAsPrefabAsset(hud.gameObject, PrefabDir + "/GameScreen.prefab");
            PrefabUtility.SaveAsPrefabAsset(hud.gameObject, ResourcePrefab);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[一裙又一裙] 关卡预制已写入 Prefabs/Game/GameScreen 和 Resources/Prefabs/GameScreen");
        }

        public static void BindGameSprites(GameDatabase database)
        {
            if (database == null) return;
            database.btnGameUndo = Load("Ui/Game/btn_undo");
            database.btnGameShuffle = Load("Ui/Game/btn_shuffle");
            database.btnGameBack = Load("Ui/Game/btn_back");
            database.btnGameSteps = Load("Ui/DressUp/tab_track");
            database.btnGameGear = Load("Ui/Game/btn_gear");
            database.btnGameSwap = Load("Ui/Game/btn_swap");
            database.gameBadge = Load("Ui/Game/badge");
            database.gameRod = Load("Ui/Game/rod");
            database.gamePauseBoard = Load("Ui/Game/pause_board");
            database.gameParcel = Load("Ui/Game/parcel");
            database.gameDustCover = Load("Ui/Game/dust_cover");
            database.gameCoverTag = Load("Ui/Game/cover_tag");
            database.gameLock = Load("Ui/Game/lock");
            database.gameKey = Load("Ui/Game/key");
            database.gameAlarm = Load("Ui/Game/alarm");
            database.gameBubble = Load("Ui/Game/bubble");
            database.gameGuidePointer = Load("Ui/Game/guide_pointer");
            database.dressupPanel = Load("Ui/DressUp/wardrobe_panel");
            database.dressupSave = Load("Ui/DressUp/btn_save");
            database.dressupTabOn = Load("Ui/DressUp/tab_on");
            database.dressupTabTrack = Load("Ui/DressUp/tab_track");
            database.iconHanger = Load("Ui/Game/hanger_closet");
            database.boardBgs = new System.Collections.Generic.List<Sprite>();
            database.boardHangers = new System.Collections.Generic.List<Sprite>();
            database.boardRods = new System.Collections.Generic.List<Sprite>();
            foreach (string theme in GameDatabase.BoardThemes)
            {
                bool shop = theme == "shop";
                database.boardBgs.Add(LoadJpg("Ui/Bgs/" + (shop ? "bg_shop" : "board_" + theme)));
                database.boardHangers.Add(Load("Ui/Game/hanger_" + (shop ? "closet" : theme)));
                database.boardRods.Add(Load("Ui/Game/" + (shop ? "rod" : "rod_" + theme)));
            }
            database.boardBgBand = 20;
            database.boardLaneSolved = Load("Ui/Game/lane_solved");
            database.boardCheckSolved = Load("Ui/Game/check_solved");
            database.boardPuff = Load("Ui/Game/fx_puff");
            database.boardBurst = Load("Ui/Game/fx_burst");
            EditorUtility.SetDirty(database);
        }

        static Sprite Load(string pathNoExt)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/Art/" + pathNoExt + ".png");
        }

        static Sprite LoadJpg(string pathNoExt)
        {
            var jpg = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/Art/" + pathNoExt + ".jpg");
            return jpg != null ? jpg : Load(pathNoExt);
        }
    }
}
