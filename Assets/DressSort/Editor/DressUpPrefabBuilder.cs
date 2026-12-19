using System.IO;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    public static class DressUpPrefabBuilder
    {
        const string PrefabDir = "Assets/DressSort/Prefabs/DressUp";
        const string DatabasePath = "Assets/DressSort/Data/GameDatabase.asset";

        [MenuItem("一裙又一裙/重建装扮预制", priority = 7)]
        public static void Rebuild()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "DressSort/Prefabs/DressUp"));

            var database = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
            BindSprites(database);
            UiKit.Skin = database;

            var root = new GameObject("DressUpScreenRoot", typeof(RectTransform));
            var hud = DressUpHud.Assemble((RectTransform)root.transform, database);
            hud.gameObject.name = "DressUpScreen";

            PrefabUtility.SaveAsPrefabAsset(hud.gameObject, PrefabDir + "/DressUpScreen.prefab");
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[一裙又一裙] 装扮预制已写入 Prefabs/DressUp/DressUpScreen");
        }

        public static void BindSprites(GameDatabase database)
        {
            if (database == null) return;
            database.dressupSave = Load("Ui/DressUp/btn_save");
            database.dressupBtnCream = Load("Ui/DressUp/btn_cream");
            database.dressupBtnPeach = Load("Ui/DressUp/btn_peach");
            database.dressupCard = Load("Ui/DressUp/card");
            database.dressupCardOn = Load("Ui/DressUp/card_on");
            database.socialBoardStar = Load("Ui/Social/board_rank");
            database.socialRibbonPink = Load("Ui/Social/ribbon_rank");
            database.socialRibbonRose = Load("Ui/Social/ribbon_checkin");
            database.socialClose = Load("Ui/Social/social_close");
            database.socialRowMine = Load("Ui/Social/rank_row_mine");
            EditorUtility.SetDirty(database);
        }

        static Sprite Load(string pathNoExt)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/Art/" + pathNoExt + ".png");
        }

    }
}
