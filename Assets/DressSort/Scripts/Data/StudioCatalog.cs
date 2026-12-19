using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    // Stable save indices. Append new collections without renumbering the starter or gifts.
    public static class StudioCatalog
    {
        public const int Pool = 12, Themes = 3, Regular = Pool * Themes, Starter = Regular, Count = 40;
        public const int Price = 12, Rate = 4, DailyLimit = 4, MaterialPercent = 18;
        public static readonly string[] Titles = { "甜心派对", "人鱼海湾", "月夜花园" };
        public static readonly string[] Grades = { "精巧", "稀有", "典藏" };
        public static readonly string[] Names = {
            "薄荷奶盖", // 0
            "雏菊软糖", // 1
            "蜜糖小翅", // 2
            "绒绒兔", // 3
            "草莓花仙", // 4
            "樱桃慕斯", // 5
            "可可甜圈", // 6
            "芋泥雪靴", // 7
            "幸运蝶", // 8
            "玫瑰糖霜", // 9
            "柑橘小狐", // 10
            "甜心天使", // 11
            "小鸭雨靴", // 12
            "水手之歌", // 13
            "浪花贝翼", // 14
            "珍珠贝壳", // 15
            "白羽之约", // 16
            "人鱼公主", // 17
            "云朵跑鞋", // 18
            "蓝缎舞鞋", // 19
            "碧海蝶翼", // 20
            "海星果冻", // 21
            "冰晶之舞", // 22
            "水母幻光", // 23
            "小瓢虫", // 24
            "南瓜灯", // 25
            "枫火之翼", // 26
            "丹凤朝阳", // 27
            "樱花雨", // 28
            "月光宝石", // 29
            "松林学院", // 30
            "摘星夜靴", // 31
            "霜雪之翼", // 32
            "红星球鞋", // 33
            "绿野仙踪", // 34
            "织梦星河", // 35
            "草莓奶油", // 36
            "薄荷雪兔", // 37
            "蜜桃芭蕾", // 38
            "极光雪翼", // 39
        };

        static readonly ItemDef[] items = new ItemDef[Count];
        public static int Gift(int theme) => Starter + 1 + theme;
        public static int Base(int i) => i == 37 ? 3 : i == 38 ? 19 : i == 39 ? 32 : i;
        public static int Grade(int i) => i > Starter ? 2 : i % 6 < 3 ? 0 : i % 6 < 5 ? 1 : 2;
        public static int Need(int i) => 20 + 10 * Grade(i);
        public static string Id(int i) => "spool_" + i.ToString("D2");
        public static int Index(string id) => id != null && id.Length == 8 && id.StartsWith("spool_", System.StringComparison.Ordinal)
            && int.TryParse(id.Substring(6), out int i) && i >= 0 && i < Count && id == Id(i) ? i : -1;
        public static bool Wing(int i) => i == 2 || i == 4 || i == 8 || i == 11 || i == 14 || i == 16 || i == 20 || i == 23 || i == 26 || i == 28 || i == 32 || i == 35 || i == 39;
        public static ItemDef Find(int i)
        {
            if ((uint)i >= Count) return null;
            if (items[i] == null)
            {
                var item = ScriptableObject.CreateInstance<ItemDef>();
                item.hideFlags = HideFlags.HideAndDontSave;
                item.name = item.id = Id(i);
                item.displayName = Names[i];
                item.slot = Wing(i) ? ItemSlot.Wings : ItemSlot.Shoes;
                item.boardEligible = false;
                items[i] = item;
            }
            return items[i];
        }
    }
}

