using System;
using System.Collections.Generic;
using Config;
using Sdk;
using StudentAgeDebugMod.Core;
using TheEntity;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// Tab 5: 伙伴雷达（三栏主从工作台 Master-Detail）
    /// - 中栏（240px）：伙伴列表 / 地图雷达切换 + 统一四段式搜索与紧凑列表；
    /// - 右栏（~630px）：100% 专属于当前选中伙伴的好感/关系直切/挂起事件/专属事件与热线，或选中地图直接作为瞬移目标的 4 列紧凑角色网格。
    /// </summary>
    public sealed class Tab5RelationView
    {
        private bool _showMapRadarMode;

        // 伙伴模式状态
        private string _searchQuery = "";
        private string _appliedQuery = "";
        private float _debounceUntil;
        private bool _listReady;
        private readonly List<PersonCfg> _filteredNpcs = new List<PersonCfg>();
        private int _selectedNpcId = -1;
        private int _loadedEventsNpcId = -1;
        private string _evtFilter = "";
        private readonly List<NpcRelatedEventEntry> _selectedNpcEvents = new List<NpcRelatedEventEntry>();
        private Vector2 _npcMasterScroll;
        private Vector2 _npcDetailScroll;

        // 地图雷达模式状态（选中左侧地点即直接作为瞬移目标）
        private static readonly string[] RadarFilterNames = { "全部", "有人", "空置" };
        private int _radarFilterMode;
        private string _radarSearchQuery = "";
        private int _selectedMapId = 2;
        private string _assignNpcSearch = "";
        private Vector2 _radarMasterScroll;
        private Vector2 _radarDetailScroll;
        private GUIStyle _presentNpcNormalStyle;
        private GUIStyle _presentNpcHoverStyle;
        private Texture2D _presentNpcHoverTex;

        public void Draw(float totalW)
        {
            if (!GameActions.IsInGame())
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(totalW), GUILayout.ExpandHeight(true));
                GUILayout.Label("<color=#B5580A>请先进入游戏对局后再管理伙伴关系与城市地图雷达。</color>", UiTheme.LabelStyle);
                GUILayout.EndVertical();
                return;
            }

            UiTheme.ComputeSplitWidths(totalW, 210f, 340f, out float masterW, out float detailW);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：伙伴/雷达切换 + 紧凑列表
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(masterW), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("伙伴列表", !_showMapRadarMode ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                SwitchSubMode(false);
            if (GUILayout.Button("地图雷达", _showMapRadarMode ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                SwitchSubMode(true);
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            if (_showMapRadarMode) DrawRadarMasterList();
            else DrawNpcMasterList();
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab5", totalW, 210f, 340f, masterW);

            // 右栏：固定详情与操作工作台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            if (_showMapRadarMode) DrawRadarDetailWorkbench();
            else DrawNpcDetailWorkbench(detailW);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void SwitchSubMode(bool radarMode)
        {
            if (_showMapRadarMode == radarMode) return;
            GUIUtility.keyboardControl = 0;
            GUI.FocusControl(null);
            UiTheme.ClearPendingConfirm();
            _showMapRadarMode = radarMode;
        }

        // =====================================================================
        // 模式 A：伙伴好感 / 关系 / 专属事件
        // =====================================================================

        private void DrawNpcMasterList()
        {
            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab5NpcSearch");
            string nextQ = GUILayout.TextField(_searchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextQ != _searchQuery)
            {
                _searchQuery = nextQ;
                _debounceUntil = Time.unscaledTime + 0.25f;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _searchQuery = _appliedQuery = "";
                RefreshNpcFilter();
            }
            GUILayout.EndHorizontal();

            if (!_listReady || (_searchQuery != _appliedQuery && Time.unscaledTime >= _debounceUntil))
                RefreshNpcFilter();

            // Tier 3: 统计行
            LoveData love = Singleton<RoleMgr>.Ins.GetLoveData();
            GUILayout.Label($"<color=#6E6054>共匹配 {_filteredNpcs.Count} 位角色</color>", UiTheme.SmallLabelStyle);

            // Tier 4: 列表本体
            _npcMasterScroll = GUILayout.BeginScrollView(_npcMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            int limit = Mathf.Min(_filteredNpcs.Count, 80);
            for (int i = 0; i < limit; i++)
            {
                PersonCfg pc = _filteredNpcs[i];
                if (_selectedNpcId <= 0) SelectNpc(pc.id);

                Role npc = Singleton<RoleMgr>.Ins.GetRole(pc.id);
                int relId = npc != null ? npc.Relation : 0;
                float favor = npc != null ? npc.GetFavor() : 0f;
                string relName = (Cfg.RelationCfgMap != null && Cfg.RelationCfgMap.TryGetValue(relId, out RelationCfg rc)) ? rc.name : $"关系{relId}";
                bool isLover = love != null && love.loverId == pc.id;
                bool sel = (_selectedNpcId == pc.id);
                string heart = isLover ? "♥ " : "";

                if (GUILayout.Button($"{heart}[{pc.id}] {pc.name} · {relName}({favor:F0})", sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactTightButtonStyle, GUILayout.Height(28f)))
                {
                    SelectNpc(pc.id);
                }
                GUILayout.Space(2f);
            }
            if (_filteredNpcs.Count == 0)
                GUILayout.Label("<color=#6E6054>无匹配角色</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
        }

        private void DrawNpcDetailWorkbench(float detailW)
        {
            LoveData love = Singleton<RoleMgr>.Ins.GetLoveData();

            _npcDetailScroll = GUILayout.BeginScrollView(_npcDetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            if (_selectedNpcId > 0 && Cfg.PersonCfgMap != null && Cfg.PersonCfgMap.TryGetValue(_selectedNpcId, out PersonCfg pc))
            {
                if (_loadedEventsNpcId != pc.id) SelectNpc(pc.id);

                Role npc = Singleton<RoleMgr>.Ins.GetRole(pc.id);
                int relId = npc != null ? npc.Relation : 0;
                float favor = npc != null ? npc.GetFavor() : 0f;
                string relName = (Cfg.RelationCfgMap != null && Cfg.RelationCfgMap.TryGetValue(relId, out RelationCfg rc)) ? rc.name : $"关系{relId}";
                bool isLover = love != null && love.loverId == pc.id;
                MapData mapData = Singleton<FuncMgr>.Ins?.GetMapData();
                int curMapId = mapData != null ? mapData.GetMapByNpc(pc.id) : 0;
                string mapStr = curMapId > 0 ? Phase3Actions.GetMapName(curMapId) : "未在地图";

                string loverMark = isLover ? " <color=#B83B6E>[当前恋人]</color>" : "";
                GUILayout.Label($"<color=#236B9E>[{pc.id}]</color> {pc.name}{loverMark}", UiTheme.HeaderLabelStyle);

                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"关系: <color=#217A4B>{relName}</color>  |  好感: <color=#B85D0E>{favor:F1}</color>  |  位置: <color=#6E6054>{mapStr}</color>", UiTheme.LabelStyle);

                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("好感调控:", UiTheme.SmallLabelStyle, GUILayout.Width(64f));
                if (GUILayout.Button("-100", UiTheme.CompactDangerButtonStyle, GUILayout.Height(26f))) Phase2Actions.ModifyNpcFavor(pc.id, -100f);
                if (GUILayout.Button("-20", UiTheme.CompactDangerButtonStyle, GUILayout.Height(26f))) Phase2Actions.ModifyNpcFavor(pc.id, -20f);
                if (GUILayout.Button("+20", UiTheme.CompactButtonStyle, GUILayout.Height(26f))) Phase2Actions.ModifyNpcFavor(pc.id, 20f);
                if (GUILayout.Button("+100", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f))) Phase2Actions.ModifyNpcFavor(pc.id, 100f);
                GUILayout.EndHorizontal();

                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("关系直切:", UiTheme.SmallLabelStyle, GUILayout.Width(64f));
                if (GUILayout.Button("路人(0)", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 0);
                if (GUILayout.Button("熟人(1)", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 1);
                if (GUILayout.Button("好友(3)", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 3);
                if (GUILayout.Button("挚友(5)", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 5);
                if (GUILayout.Button("至交(6)", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 6);
                if (GUILayout.Button("恋人(520)", UiTheme.CompactTightGreenButtonStyle, GUILayout.Width(80f), GUILayout.Height(26f))) Phase2Actions.SetNpcRelation(pc.id, 520);
                GUILayout.EndHorizontal();

                if (npc != null && (npc.socialEvtId > 0 || npc.loveSocialEvtId > 0 || npc.taskEvtId > 0))
                {
                    GUILayout.Space(4f);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("挂起事件:", UiTheme.SmallLabelStyle, GUILayout.Width(64f));
                    if (npc.socialEvtId > 0 && GUILayout.Button($"社交 #{npc.socialEvtId}", UiTheme.CompactTightButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
                        Phase2Actions.TriggerNpcExclusiveEvent(pc.id, npc.socialEvtId);
                    if (npc.loveSocialEvtId > 0 && GUILayout.Button($"恋爱 #{npc.loveSocialEvtId}", UiTheme.CompactTightButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
                        Phase2Actions.TriggerNpcExclusiveEvent(pc.id, npc.loveSocialEvtId);
                    if (npc.taskEvtId > 0 && GUILayout.Button($"心愿 #{npc.taskEvtId}", UiTheme.CompactTightButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
                        Phase2Actions.TriggerNpcExclusiveEvent(pc.id, npc.taskEvtId);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("清除挂起", UiTheme.CompactDangerButtonStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                        Phase2Actions.ClearNpcPendingEvents(pc.id);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();

                // 专属关联事件与热线独立展示区
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"专属关联事件与热线（共 {_selectedNpcEvents.Count} 条）", UiTheme.HeaderLabelStyle);
                GUILayout.FlexibleSpace();
                GUILayout.Label("筛选:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
                GUI.SetNextControlName("Input_Tab5NpcEvtFilter");
                _evtFilter = GUILayout.TextField(_evtFilter, UiTheme.TextFieldStyle, GUILayout.Width(116f));
                if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                    _evtFilter = "";
                GUILayout.EndHorizontal();

                int shownEvts = 0;
                const int maxShow = 150;
                for (int e = 0; e < _selectedNpcEvents.Count; e++)
                {
                    NpcRelatedEventEntry entry = _selectedNpcEvents[e];
                    EvtCfg ec = entry.Cfg;
                    string rawTitle = !string.IsNullOrEmpty(ec.title) ? ec.title : ec.desc;
                    float evtTitleMaxW = Mathf.Max(140f, detailW - 280f);
                    string title = UiTheme.TruncateToWidth(GameActions.StripRichText(rawTitle), UiTheme.SmallLabelStyle, evtTitleMaxW);

                    if (!string.IsNullOrWhiteSpace(_evtFilter))
                    {
                        string blob = $"{ec.id} {ec.title} {ec.desc} {entry.MatchSource} {ec.type}".ToLowerInvariant();
                        if (!GameActions.MatchesMultiKeyword(blob, _evtFilter)) continue;
                    }
                    if (++shownEvts > maxShow)
                    {
                        GUILayout.Label($"<color=#6E6054>已展示前 {maxShow} 条，请输入关键词缩小范围...</color>", UiTheme.SmallLabelStyle);
                        break;
                    }

                    string srcColor = entry.IsHotline ? "#B5580A" : (entry.MatchSource == "直属" ? "#217A4B" : "#236B9E");
                    string hotlineKind = ec.type == 71 ? "来电热线" : "去电热线";
                    string tag = entry.IsHotline ? $" <color=#B5580A>[{hotlineKind}]</color>" : $" <color={srcColor}>[{entry.MatchSource}]</color>";

                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    GUILayout.Label($"<color=#236B9E>[{ec.id}]</color> {title} <color=#6E6054>(t={ec.type})</color>{tag}", UiTheme.SmallLabelStyle);
                    if (entry.IsHotline)
                    {
                        if (GUILayout.Button("触发热线", UiTheme.CompactGreenButtonStyle, GUILayout.Width(86f), GUILayout.Height(24f)))
                            Phase2Actions.TriggerHotlineEvent(pc.id, ec.id);
                    }
                    else if (GUILayout.Button("触发", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(24f)))
                    {
                        Phase2Actions.TriggerNpcExclusiveEvent(pc.id, ec.id);
                    }
                    GUILayout.EndHorizontal();
                }
                if (shownEvts == 0)
                    GUILayout.Label("<color=#6E6054>无匹配的角色关联事件。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                GUILayout.Label("<color=#6E6054>请在左侧选择任意伙伴查看详情与操作。</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.EndScrollView();
        }

        private void SelectNpc(int npcId)
        {
            if (_selectedNpcId == npcId && _loadedEventsNpcId == npcId) return;
            _selectedNpcId = npcId;
            _loadedEventsNpcId = npcId;
            _evtFilter = "";
            _npcDetailScroll = Vector2.zero;
            _selectedNpcEvents.Clear();
            _selectedNpcEvents.AddRange(Phase3Actions.FindNpcRelatedEvents(npcId));
        }

        private void RefreshNpcFilter()
        {
            _listReady = true;
            _appliedQuery = _searchQuery;
            _filteredNpcs.Clear();
            if (Cfg.PersonCfgMap == null) return;
            foreach (var kv in Cfg.PersonCfgMap)
            {
                if (kv.Key == 0) continue;
                PersonCfg pc = kv.Value;
                string nick = pc.nicknames != null ? string.Join(" ", pc.nicknames) : "";
                string blob = $"{pc.id} {pc.name} {nick} {pc.note}".ToLowerInvariant();
                if (GameActions.MatchesMultiKeyword(blob, _appliedQuery))
                    _filteredNpcs.Add(pc);
            }
            _filteredNpcs.Sort((a, b) => a.id.CompareTo(b.id));
        }

        // =====================================================================
        // 模式 B：城市地图 NPC 雷达（选中左侧地点即直接作为瞬移目标）
        // =====================================================================

        private void DrawRadarMasterList()
        {
            List<MapCfg> allMaps = Phase3Actions.GetAllValidMaps();
            Dictionary<int, List<int>> grouped = Phase3Actions.ScanNpcLocationsByMap();

            // Tier 1 补充筛选
            GUILayout.BeginHorizontal();
            for (int i = 0; i < RadarFilterNames.Length; i++)
            {
                if (GUILayout.Button(RadarFilterNames[i], _radarFilterMode == i ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
                    _radarFilterMode = i;
            }
            GUILayout.EndHorizontal();

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab5RadarSearch");
            _radarSearchQuery = GUILayout.TextField(_radarSearchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                _radarSearchQuery = "";
            GUILayout.EndHorizontal();

            List<MapCfg> matchedMaps = new List<MapCfg>(allMaps.Count);
            for (int i = 0; i < allMaps.Count; i++)
            {
                MapCfg mc = allMaps[i];
                List<int> rawNpcs = grouped.TryGetValue(mc.id, out List<int> list) ? list : null;
                int cnt = rawNpcs != null ? rawNpcs.Count : 0;

                if (_radarFilterMode == 1 && cnt == 0) continue;
                if (_radarFilterMode == 2 && cnt > 0) continue;

                bool mapMatches = string.IsNullOrWhiteSpace(_radarSearchQuery)
                    || GameActions.MatchesMultiKeyword($"{mc.id} {mc.name} {mc.shortName}".ToLowerInvariant(), _radarSearchQuery);
                bool npcMatches = false;
                if (!mapMatches && rawNpcs != null)
                {
                    for (int n = 0; n < rawNpcs.Count; n++)
                    {
                        if (GameActions.MatchesMultiKeyword($"{rawNpcs[n]} {GameActions.GetNpcName(rawNpcs[n])}".ToLowerInvariant(), _radarSearchQuery))
                        {
                            npcMatches = true;
                            break;
                        }
                    }
                }
                if (mapMatches || npcMatches)
                    matchedMaps.Add(mc);
            }

            // Tier 3: 统计行
            GUILayout.Label($"<color=#6E6054>共匹配 {matchedMaps.Count} 处地点</color>", UiTheme.SmallLabelStyle);

            // Tier 4: 列表本体
            _radarMasterScroll = GUILayout.BeginScrollView(_radarMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            for (int i = 0; i < matchedMaps.Count; i++)
            {
                MapCfg mc = matchedMaps[i];
                int cnt = grouped.TryGetValue(mc.id, out List<int> list) && list != null ? list.Count : 0;
                bool sel = (_selectedMapId == mc.id);
                if (GUILayout.Button($"[{mc.id}] {Phase3Actions.GetMapName(mc.id)} ({cnt}人)", sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactTightButtonStyle, GUILayout.Height(26f)))
                    _selectedMapId = mc.id;
                GUILayout.Space(2f);
            }
            if (matchedMaps.Count == 0)
                GUILayout.Label("<color=#6E6054>无匹配地点</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
        }

        private void DrawRadarDetailWorkbench()
        {
            Dictionary<int, List<int>> grouped = Phase3Actions.ScanNpcLocationsByMap();
            string curMapName = Phase3Actions.GetMapName(_selectedMapId);

            _radarDetailScroll = GUILayout.BeginScrollView(_radarDetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            // 1. 顶部操作提示与全地图解锁
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("<color=#6E6054>点击左侧任意地点后，下方点选角色即可直接瞬移至该地点</color>", UiTheme.SmallLabelStyle);
            if (GUILayout.Button("解锁全部地图场景", UiTheme.CompactGreenButtonStyle, GUILayout.Width(136f), GUILayout.Height(26f)))
                Phase3Actions.UnlockAllMapScenes();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // 2. 当前选中地点在场 NPC 展示（悬停显示 "- [ID] 名字" 并可点击直接移出当前地点）
            List<int> npcs = grouped.TryGetValue(_selectedMapId, out List<int> list) ? list : null;
            int cnt = npcs != null ? npcs.Count : 0;

            GUILayout.Space(6f);
            GUILayout.Label($"地点详情：[{_selectedMapId}] {curMapName}（当前在场 {cnt} 人，悬停点击可移出）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            if (cnt == 0)
            {
                GUILayout.Label("<color=#6E6054>当前地点无人停留，可在下方直接点击任意角色瞬移至此。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                EnsurePresentNpcStyles();
                const int badgeCols = 3;
                int pendingRemoveNpcId = -1;
                for (int n = 0; n < cnt; n += badgeCols)
                {
                    GUILayout.BeginHorizontal();
                    int nEnd = Mathf.Min(n + badgeCols, cnt);
                    for (int k = n; k < nEnd; k++)
                    {
                        int nid = npcs[k];
                        Role r = Singleton<RoleMgr>.Ins.GetRole(nid);
                        bool hasEvt = r != null && (r.taskEvtId > 0 || r.socialEvtId > 0 || r.loveSocialEvtId > 0);
                        string star = hasEvt ? "★" : "";
                        string npcName = GameActions.GetNpcName(nid);

                        Rect cellRect = GUILayoutUtility.GetRect(GUIContent.none, _presentNpcNormalStyle, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
                        bool isHover = Event.current != null && cellRect.Contains(Event.current.mousePosition);
                        string labelText = isHover ? $"- {star}[{nid}] {npcName}" : $"{star}[{nid}] {npcName}";
                        if (GUI.Button(cellRect, labelText, isHover ? _presentNpcHoverStyle : _presentNpcNormalStyle))
                        {
                            pendingRemoveNpcId = nid;
                        }
                    }
                    for (int pad = nEnd - n; pad < badgeCols; pad++)
                    {
                        GUILayoutUtility.GetRect(GUIContent.none, _presentNpcNormalStyle, GUILayout.ExpandWidth(true), GUILayout.Height(24f));
                    }
                    GUILayout.EndHorizontal();
                }

                if (pendingRemoveNpcId > 0)
                {
                    Phase3Actions.RemoveRoleFromMap(pendingRemoveNpcId, _selectedMapId);
                }
            }
            GUILayout.EndVertical();

            // 3. 点选角色直接瞬移至当前选中地点（4 列紧凑网格）
            GUILayout.Space(6f);
            GUILayout.Label($"将任意角色直接瞬移至「{curMapName}」", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("搜索角色:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab5AssignNpc");
            _assignNpcSearch = GUILayout.TextField(_assignNpcSearch, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                _assignNpcSearch = "";
            GUILayout.EndHorizontal();

            List<PersonCfg> candidates = new List<PersonCfg>();
            if (Cfg.PersonCfgMap != null)
            {
                foreach (var kv in Cfg.PersonCfgMap)
                {
                    if (kv.Key <= 0) continue;
                    PersonCfg pc = kv.Value;
                    if (GameActions.MatchesMultiKeyword($"{pc.id} {pc.name}".ToLowerInvariant(), _assignNpcSearch))
                        candidates.Add(pc);
                }
                candidates.Sort((a, b) => a.id.CompareTo(b.id));
            }

            GUILayout.Space(4f);
            int pickLimit = Mathf.Min(candidates.Count, 24);
            const int cols = 4;
            for (int rIdx = 0; rIdx < pickLimit; rIdx += cols)
            {
                GUILayout.BeginHorizontal();
                int rEnd = Mathf.Min(rIdx + cols, pickLimit);
                for (int cIdx = rIdx; cIdx < rEnd; cIdx++)
                {
                    PersonCfg cand = candidates[cIdx];
                    if (GUILayout.Button($"+ [{cand.id}] {cand.name}", UiTheme.CompactTightButtonStyle, GUILayout.Height(26f)))
                        Phase3Actions.MoveNpcToMap(cand.id, _selectedMapId);
                }
                for (int pad = rEnd - rIdx; pad < cols; pad++)
                    GUILayout.Label("", GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
            }
            if (candidates.Count > 24)
                GUILayout.Label($"<color=#6E6054>共匹配 {candidates.Count} 位角色（已显示前 24 位），请输入姓名或 ID 缩小范围。</color>", UiTheme.SmallLabelStyle);
            else if (candidates.Count == 0)
                GUILayout.Label("<color=#6E6054>无匹配角色。</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        private void EnsurePresentNpcStyles()
        {
            if (_presentNpcHoverTex == null)
            {
                _presentNpcHoverTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _presentNpcHoverTex.hideFlags = HideFlags.HideAndDontSave;
                _presentNpcHoverTex.SetPixel(0, 0, new Color(0.965f, 0.865f, 0.85f, 0.96f));
                _presentNpcHoverTex.Apply();
            }

            if (_presentNpcNormalStyle == null)
            {
                Color blueText = new Color(0x23 / 255f, 0x6B / 255f, 0x9E / 255f, 1f);
                Color redText = new Color(0xB8 / 255f, 0x32 / 255f, 0x27 / 255f, 1f);

                _presentNpcNormalStyle = new GUIStyle(UiTheme.SmallLabelStyle)
                {
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(6, 6, 2, 2),
                    margin = new RectOffset(2, 2, 1, 1)
                };
                _presentNpcNormalStyle.normal.background = null;
                _presentNpcNormalStyle.hover.background = null;
                _presentNpcNormalStyle.active.background = null;
                _presentNpcNormalStyle.normal.textColor = blueText;
                _presentNpcNormalStyle.hover.textColor = blueText;
                _presentNpcNormalStyle.active.textColor = blueText;

                _presentNpcHoverStyle = new GUIStyle(_presentNpcNormalStyle);
                _presentNpcHoverStyle.normal.background = _presentNpcHoverTex;
                _presentNpcHoverStyle.hover.background = _presentNpcHoverTex;
                _presentNpcHoverStyle.active.background = _presentNpcHoverTex;
                _presentNpcHoverStyle.normal.textColor = redText;
                _presentNpcHoverStyle.hover.textColor = redText;
                _presentNpcHoverStyle.active.textColor = redText;
            }

            Font f = UiTheme.SmallLabelStyle != null ? UiTheme.SmallLabelStyle.font : null;
            if (f != null && _presentNpcNormalStyle.font != f)
            {
                _presentNpcNormalStyle.font = f;
                _presentNpcHoverStyle.font = f;
            }
        }
    }
}
