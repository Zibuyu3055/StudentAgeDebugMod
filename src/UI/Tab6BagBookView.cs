using System;
using System.Collections.Generic;
using Config;
using Sdk;
using StudentAgeDebugMod.Core;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// Tab 6: 物品书库（三栏主从工作台 Master-Detail）
    /// - 中栏：8 类筛选 + 防抖搜索 + 仅看已有 + 分页单行紧凑列表；
    /// - 右栏：固定物品/书籍详情、完整简介与发收/珍视装卸/移除清空工作台。
    /// </summary>
    public sealed class Tab6BagBookView
    {
        private static readonly int[] CatIds = { 0, 2, 1, 4, 5, 6, 7, 3 };
        private static readonly string[] CatNames = { "全部", "珍视", "消耗品", "工具", "礼物", "服装", "发型", "书籍" };

        private int _selectedCatIdx;
        private string _searchQuery = "";
        private string _appliedQuery = "";
        private int _appliedCatIdx = -1;
        private bool _onlyOwned;
        private bool _filterDirty = true;
        private float _debounceUntil;
        private string _grantCountInput = "1";
        private int _page;
        private const int PageSize = 35;

        private int _selectedItemId = -1;
        private int _selectedBookId = -1;
        private Vector2 _masterScroll;
        private Vector2 _detailScroll;

        private readonly List<ItemCfg> _filteredItems = new List<ItemCfg>();
        private readonly List<BookCfg> _filteredBooks = new List<BookCfg>();

        public void Draw(float totalW)
        {
            if (!GameActions.IsInGame())
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(totalW), GUILayout.ExpandHeight(true));
                GUILayout.Label("<color=#B5580A>请先进入游戏对局后再管理背包与书库。</color>", UiTheme.LabelStyle);
                GUILayout.EndVertical();
                return;
            }

            if (_filterDirty || _appliedCatIdx != _selectedCatIdx || (_searchQuery != _appliedQuery && Time.unscaledTime >= _debounceUntil))
                RefreshFilter();

            bool isBookMode = CatIds[_selectedCatIdx] == 3;
            UiTheme.ComputeSplitWidths(totalW, 240f, 320f, out float masterW, out float detailW);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：Tier 1 分类条 + Tier 2 搜索/清空 + Tier 3 统计/仅看已有/翻页 + Tier 4 紧凑列表
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(masterW), GUILayout.ExpandHeight(true));
            DrawCategoryRow(0, 4);
            GUILayout.Space(2f);
            DrawCategoryRow(4, 8);

            GUILayout.Space(3f);
            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab6Search");
            string nextQ = GUILayout.TextField(_searchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextQ != _searchQuery)
            {
                _searchQuery = nextQ;
                _debounceUntil = Time.unscaledTime + 0.25f;
                _page = 0;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _searchQuery = _appliedQuery = "";
                _page = 0;
                _filterDirty = true;
            }
            GUILayout.EndHorizontal();

            int totalCount = isBookMode ? _filteredBooks.Count : _filteredItems.Count;
            int totalPages = Mathf.Max(1, (totalCount + PageSize - 1) / PageSize);
            _page = Mathf.Clamp(_page, 0, totalPages - 1);

            // Tier 3: 统计 + 仅看已有 + 翻页
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#6E6054>共{totalCount} ({_page + 1}/{totalPages})</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            bool nextOnlyOwned = UiTheme.DrawToggle(_onlyOwned, "已有", GUILayout.Width(100f), GUILayout.Height(22f));
            if (nextOnlyOwned != _onlyOwned)
            {
                _onlyOwned = nextOnlyOwned;
                _page = 0;
                _filterDirty = true;
            }
            GUI.enabled = _page > 0;
            if (GUILayout.Button("◀", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _page--;
            GUI.enabled = _page < totalPages - 1;
            if (GUILayout.Button("▶", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _page++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            BagMgr bag = Singleton<BagMgr>.Ins;
            _masterScroll = GUILayout.BeginScrollView(_masterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            int start = _page * PageSize;
            int end = Mathf.Min(totalCount, start + PageSize);
            float itemMaxW = Mathf.Max(80f, masterW - 44f);

            if (isBookMode)
            {
                for (int i = start; i < end; i++)
                {
                    BookCfg bc = _filteredBooks[i];
                    if (_selectedBookId <= 0) _selectedBookId = bc.id;
                    BookData owned = bag.GetBagData(3, bc.id) as BookData;
                    bool hasBook = owned != null && owned.cnt > 0;
                    bool sel = (_selectedBookId == bc.id);
                    string mark = hasBook ? $" ({owned.state})" : "";
                    GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                    string fitted = UiTheme.TruncateToWidth($"[{bc.id}] 《{bc.name}》{mark}", btnStyle, itemMaxW);
                    if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                        _selectedBookId = bc.id;
                    GUILayout.Space(2f);
                }
            }
            else
            {
                for (int i = start; i < end; i++)
                {
                    ItemCfg ic = _filteredItems[i];
                    if (_selectedItemId <= 0) _selectedItemId = ic.id;
                    Phase2Actions.GetItemOwnedInfo(ic.id, out long ownedCnt, out bool isEquipped);
                    bool sel = (_selectedItemId == ic.id);
                    string badge = isEquipped ? " ★装" : (ownedCnt > 0 ? $" ×{ownedCnt}" : "");
                    GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                    string fitted = UiTheme.TruncateToWidth($"[{ic.id}] {ic.name}{badge}", btnStyle, itemMaxW);
                    if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                        _selectedItemId = ic.id;
                    GUILayout.Space(2f);
                }
            }

            if (totalCount == 0)
                GUILayout.Label("<color=#6E6054>当前筛选无匹配项</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab6", totalW, 240f, 320f, masterW);

            // 右栏：固定详情与操作工作台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            if (isBookMode) DrawBookDetailWorkbench(bag);
            else DrawItemDetailWorkbench();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void DrawCategoryRow(int startIdx, int endIdxExclusive)
        {
            GUILayout.BeginHorizontal();
            for (int i = startIdx; i < endIdxExclusive; i++)
            {
                if (GUILayout.Button(CatNames[i], _selectedCatIdx == i ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
                {
                    if (_selectedCatIdx != i)
                    {
                        GUIUtility.keyboardControl = 0;
                        GUI.FocusControl(null);
                        UiTheme.ClearPendingConfirm();
                        _selectedCatIdx = i;
                        _page = 0;
                        _selectedItemId = -1;
                        _selectedBookId = -1;
                        _filterDirty = true;
                    }
                }
            }
            GUILayout.EndHorizontal();
        }

        private void DrawBookDetailWorkbench(BagMgr bag)
        {
            // 1. 书库全局阅读捷径卡
            GUILayout.Label("阅读与书库快捷调控", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label("当前在读: " + GameActions.GetCurrentReadingBookSummary(), UiTheme.SmallLabelStyle);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("当前书读满并领悟", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
                GameActions.FinishCurrentReadingBook(alsoUnderstandNow: true);
            if (GUILayout.Button("主题阅读一键读满", UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                Phase2Actions.MaxCurrentThemeReading();
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("背包全部未读书读满领悟", UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                Phase2Actions.FinishAndUnderstandAllOwnedBooks(includeAllCfgBooks: false);
            if (GUILayout.Button("全图鉴书籍入包并全领悟", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
            {
                Phase2Actions.FinishAndUnderstandAllOwnedBooks(includeAllCfgBooks: true);
                _filterDirty = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // 2. 当前选中书籍详情与操作卡
            GUILayout.Space(6f);
            BookCfg cur = (_selectedBookId > 0 && Cfg.BookCfgMap != null && Cfg.BookCfgMap.TryGetValue(_selectedBookId, out BookCfg found))
                ? found
                : (_filteredBooks.Count > 0 ? _filteredBooks[0] : null);

            if (cur != null)
            {
                _selectedBookId = cur.id;
                BookData owned = bag.GetBagData(3, cur.id) as BookData;
                bool hasBook = owned != null && owned.cnt > 0;
                string stateStr = hasBook ? $"<color=#1F7A48>[已拥有 · {owned.state}]</color>" : "<color=#6E6054>[未拥有]</color>";

                GUILayout.Label($"<color=#236B9E>[{cur.id}]</color> 《{cur.name}》 {stateStr}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label(!string.IsNullOrEmpty(cur.desc) ? GameActions.StripRichText(cur.desc) : "<color=#6E6054>无简介</color>", UiTheme.SmallLabelStyle);

                GUILayout.Space(8f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("发入书架", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                {
                    Phase2Actions.AddBookToBag(cur.id, finishAndUnderstand: false);
                    if (_onlyOwned) _filterDirty = true;
                }
                if (GUILayout.Button("入包并读满领悟", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                {
                    Phase2Actions.AddBookToBag(cur.id, finishAndUnderstand: true);
                    if (_onlyOwned) _filterDirty = true;
                }
                GUI.enabled = hasBook;
                if (UiTheme.DrawConfirmDangerButton($"tab6_del_book_{cur.id}", "移除书籍", 88f, compact: true, height: 28f, protectActionTag: "移除书籍"))
                {
                    Phase2Actions.RemoveBookFromBag(cur.id);
                    if (_onlyOwned) _filterDirty = true;
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label("<color=#6E6054>请在左侧选择任意书籍条目。</color>", UiTheme.SmallLabelStyle);
            }
        }

        private void DrawItemDetailWorkbench()
        {
            ItemCfg cur = (_selectedItemId > 0 && Cfg.ItemCfgMap != null && Cfg.ItemCfgMap.TryGetValue(_selectedItemId, out ItemCfg found))
                ? found
                : (_filteredItems.Count > 0 ? _filteredItems[0] : null);

            if (cur == null)
            {
                GUILayout.Label("<color=#6E6054>当前筛选无匹配物品，请调整左侧搜索或分类。</color>", UiTheme.SmallLabelStyle);
                return;
            }

            _selectedItemId = cur.id;
            Phase2Actions.GetItemOwnedInfo(cur.id, out long ownedCnt, out bool isEquipped);
            string typeLabel = GetItemTypeName(cur.type);
            string ownTag = ownedCnt > 0 ? $"<color=#1F7A48>[已有 ×{ownedCnt}]</color>" : "<color=#6E6054>[未拥有]</color>";
            string eqTag = isEquipped ? " <color=#B85D0E>[已装备于珍视栏]</color>" : "";
            string exTag = Phase2Actions.IsExclusiveGiftItem(cur.id) ? " <color=#B83B6E>[角色专属赠礼]</color>" : "";
            string dlcTag = cur.needDLC > 0 ? " <color=#B85D0E>[DLC]</color>" : "";

            GUILayout.Label($"<color=#236B9E>[{cur.id}]</color> {cur.name} <color=#6E6054>({typeLabel})</color>", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"{ownTag}{eqTag}{exTag}{dlcTag}", UiTheme.LabelStyle);
            GUILayout.Space(4f);
            GUILayout.Label(!string.IsNullOrEmpty(cur.desc) ? GameActions.StripRichText(cur.desc) : "<color=#6E6054>该物品无附加描述。</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(6f);
            GUILayout.Label("背包数量与珍视装配操作", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);

            int grantCnt = int.TryParse(_grantCountInput, out int parsedCnt) && parsedCnt > 0 ? parsedCnt : 1;
            GUILayout.BeginHorizontal();
            GUILayout.Label("自定义数量:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab6Count");
            _grantCountInput = GUILayout.TextField(_grantCountInput, UiTheme.TextFieldStyle, GUILayout.Width(58f));
            if (GUILayout.Button($"发入 ×{grantCnt}", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
            {
                Phase2Actions.AddItemToBag(cur.id, grantCnt, alsoEquipCherish: false);
                if (_onlyOwned) _filterDirty = true;
            }
            if (GUILayout.Button("+1", UiTheme.CompactButtonStyle, GUILayout.Width(48f), GUILayout.Height(28f)))
            {
                Phase2Actions.AddItemToBag(cur.id, 1, alsoEquipCherish: false);
                if (_onlyOwned) _filterDirty = true;
            }
            if (GUILayout.Button("+5", UiTheme.CompactButtonStyle, GUILayout.Width(48f), GUILayout.Height(28f)))
            {
                Phase2Actions.AddItemToBag(cur.id, 5, alsoEquipCherish: false);
                if (_onlyOwned) _filterDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (cur.type == 2)
            {
                if (isEquipped)
                {
                    if (GUILayout.Button("从珍视栏卸下", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f)))
                        Phase2Actions.UnequipCherishItem(cur.id);
                }
                else
                {
                    if (GUILayout.Button("发入并装入珍视栏", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                    {
                        Phase2Actions.AddItemToBag(cur.id, 1, alsoEquipCherish: true);
                        if (_onlyOwned) _filterDirty = true;
                    }
                }
            }
            else
            {
                GUI.enabled = ownedCnt > 0;
                if (GUILayout.Button("减少 1 个", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f)))
                {
                    Phase2Actions.RemoveItemFromBag(cur.id, 1);
                    if (_onlyOwned) _filterDirty = true;
                }
                GUI.enabled = true;
            }

            GUI.enabled = ownedCnt > 0;
            if (UiTheme.DrawConfirmDangerButton($"tab6_clr_item_{cur.id}", "清空库存", 96f, compact: true, height: 28f, protectActionTag: "清空背包物品"))
            {
                Phase2Actions.ClearItemFromBag(cur.id);
                if (_onlyOwned) _filterDirty = true;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void RefreshFilter()
        {
            _filterDirty = false;
            _appliedCatIdx = _selectedCatIdx;
            _appliedQuery = _searchQuery;
            int catType = CatIds[_selectedCatIdx];
            BagMgr bag = Singleton<BagMgr>.Ins;

            if (catType == 3)
            {
                _filteredBooks.Clear();
                if (Cfg.BookCfgMap != null)
                {
                    foreach (var kv in Cfg.BookCfgMap)
                    {
                        BookCfg bc = kv.Value;
                        if (_onlyOwned)
                        {
                            BookData owned = bag?.GetBagData(3, bc.id) as BookData;
                            if (owned == null || owned.cnt <= 0) continue;
                        }
                        string blob = $"{bc.id} {bc.name} {bc.desc}".ToLowerInvariant();
                        if (GameActions.MatchesMultiKeyword(blob, _appliedQuery))
                            _filteredBooks.Add(bc);
                    }
                    _filteredBooks.Sort((a, b) => a.id.CompareTo(b.id));
                }
            }
            else
            {
                _filteredItems.Clear();
                if (Cfg.ItemCfgMap != null)
                {
                    foreach (var kv in Cfg.ItemCfgMap)
                    {
                        ItemCfg ic = kv.Value;
                        if (catType == 5)
                        {
                            if (!Phase2Actions.IsGiftableItem(ic)) continue;
                        }
                        else if (catType != 0 && ic.type != catType)
                        {
                            continue;
                        }
                        if (_onlyOwned)
                        {
                            Phase2Actions.GetItemOwnedInfo(ic.id, out long cnt, out _);
                            if (cnt <= 0) continue;
                        }
                        string blob = $"{ic.id} {ic.name} {ic.desc}".ToLowerInvariant();
                        if (GameActions.MatchesMultiKeyword(blob, _appliedQuery))
                            _filteredItems.Add(ic);
                    }
                    _filteredItems.Sort((a, b) => a.id.CompareTo(b.id));
                }
            }
        }

        private static string GetItemTypeName(int type)
        {
            switch (type)
            {
                case 1: return "消耗品";
                case 2: return "珍视";
                case 3: return "书籍";
                case 4: return "工具";
                case 5: return "礼物";
                case 6: return "服装";
                case 7: return "发型";
                default: return "类型" + type;
            }
        }
    }
}
