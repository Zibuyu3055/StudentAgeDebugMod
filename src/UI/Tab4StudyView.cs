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
    /// Tab 4: 学业结局（三栏主从工作台 Master-Detail）
    /// - 中栏：3 子域切换（学科 / 兴趣专长 / 大学职业）+ 紧凑单行对象列表；
    /// - 右栏：固定详情与操作工作台（零展开跳动、零右边缘裁切）。
    /// </summary>
    public sealed class Tab4StudyView
    {
        private int _subMode; // 0=学科与考试  1=兴趣与专长  2=大学与职业推演

        // 模式 0：学科与大学选修课
        private int _selectedCourseId = 1;      // 1~5 主科；0 表示选中大学选修课
        private int _selectedCollegeId = 0;
        private int _jumpStage;
        private string _jumpChapterInput = "1";
        private string _effInput = "100";
        private string _collegeQuery = "";
        private string _appliedCollegeQuery = "";
        private float _collegeDebounceUntil;
        private readonly List<KnowledgeTreeCfg> _collegeFiltered = new List<KnowledgeTreeCfg>();
        private bool _collegeListReady;
        private Vector2 _studyMasterScroll;
        private Vector2 _studyDetailScroll;

        // 模式 1：兴趣与专长
        private int _selectedHobbySkillId = -1; // >0 选中已学兴趣
        private int _selectedAchId = -1;        // >0 选中专长
        private bool _showAddSkillDrawer;
        private string _achQuery = "";
        private string _appliedAchQuery = "";
        private float _achDebounceUntil;
        private bool _onlyActiveAch;
        private int _achPage;
        private const int AchPageSize = 30;
        private readonly List<AchievementCfg> _achFiltered = new List<AchievementCfg>();
        private bool _achListReady;
        private Vector2 _skillMasterScroll;
        private Vector2 _skillDetailScroll;

        // 模式 2：大学与职业推演
        private readonly Tab9EndingJobView _endingView = new Tab9EndingJobView();

        private static readonly int[] SubjectIds = { 1, 2, 3, 4, 5 };

        public void Draw(float totalW)
        {
            if (!GameActions.IsInGame())
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(totalW), GUILayout.ExpandHeight(true));
                GUILayout.Label("<color=#B5580A>请先进入游戏对局后再使用学业、兴趣与结局调试功能。</color>", UiTheme.LabelStyle);
                GUILayout.EndVertical();
                return;
            }

            UiTheme.ComputeSplitWidths(totalW, 240f, 320f, out float masterW, out float detailW);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：3 模式切换 + 精简对象列表
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(masterW), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("学科考试", _subMode == 0 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchSubMode(0);
            if (GUILayout.Button("兴趣专长", _subMode == 1 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchSubMode(1);
            if (GUILayout.Button("大学职业", _subMode == 2 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchSubMode(2);
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            switch (_subMode)
            {
                case 0: DrawStudyMasterList(); break;
                case 1: DrawSkillMasterList(); break;
                case 2: _endingView.DrawMasterList(); break;
            }
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab4", totalW, 240f, 320f, masterW);

            // 右栏：固定详情与操作工作台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            switch (_subMode)
            {
                case 0: DrawStudyDetailWorkbench(); break;
                case 1: DrawSkillDetailWorkbench(); break;
                case 2: _endingView.DrawDetailWorkbench(); break;
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void SwitchSubMode(int next)
        {
            if (_subMode == next) return;
            GUIUtility.keyboardControl = 0;
            GUI.FocusControl(null);
            UiTheme.ClearPendingConfirm();
            _subMode = next;
        }

        // =====================================================================
        // 模式 0：学科与大学选修课
        // =====================================================================

        private void DrawStudyMasterList()
        {
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            if (study == null) return;

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab4College");
            string nextQ = GUILayout.TextField(_collegeQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextQ != _collegeQuery)
            {
                _collegeQuery = nextQ;
                _collegeDebounceUntil = Time.unscaledTime + 0.25f;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _collegeQuery = _appliedCollegeQuery = "";
                _collegeListReady = false;
            }
            GUILayout.EndHorizontal();

            if (!_collegeListReady || (_collegeQuery != _appliedCollegeQuery && Time.unscaledTime >= _collegeDebounceUntil))
                RefreshCollegeFilter();

            // Tier 3: 统计行
            GUILayout.Label($"<color=#6E6054>主科 5 门 · 大学选修 {_collegeFiltered.Count} 门</color>", UiTheme.SmallLabelStyle);

            // Tier 4: 列表本体
            _studyMasterScroll = GUILayout.BeginScrollView(_studyMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            GUILayout.Label("<color=#1F7A48>■ 主修学科 (5科)</color>", UiTheme.SmallLabelStyle);
            for (int i = 0; i < SubjectIds.Length; i++)
            {
                int cid = SubjectIds[i];
                string cname = (Cfg.KnowledgeCfgMap != null && Cfg.KnowledgeCfgMap.TryGetValue(cid, out KnowledgeCfg kc)) ? kc.name : $"科#{cid}";
                bool selectedCourse = study.SelectedCourses != null && study.SelectedCourses.Contains(cid);
                int score = study.CourseDict != null && study.CourseDict.TryGetValue(cid, out CourseData cd) ? cd.score : 0;
                bool isCur = (_selectedCourseId == cid);
                string tag = selectedCourse ? "在修" : "未选";
                if (GUILayout.Button($"[{tag}] {cname}   估分:{score}", isCur ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                {
                    _selectedCourseId = cid;
                    _selectedCollegeId = 0;
                }
                GUILayout.Space(2f);
            }

            GUILayout.Space(6f);
            GUILayout.Label($"<color=#236B9E>■ 大学选修课 (已修 {study.GetLearnedCollegeKnowledgeCnt()} 门)</color>", UiTheme.SmallLabelStyle);
            int showLimit = Mathf.Min(_collegeFiltered.Count, 40);
            for (int i = 0; i < showLimit; i++)
            {
                KnowledgeTreeCfg ktc = _collegeFiltered[i];
                bool finished = study.finishKnowledges != null && study.finishKnowledges.Contains(ktc.id);
                bool isCur = (_selectedCourseId == 0 && _selectedCollegeId == ktc.id);
                string mark = finished ? " ✓" : "";
                if (GUILayout.Button($"[{ktc.id}] {ktc.name}{mark}", isCur ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                {
                    _selectedCourseId = 0;
                    _selectedCollegeId = ktc.id;
                }
                GUILayout.Space(2f);
            }
            if (_collegeFiltered.Count > 40)
                GUILayout.Label($"<color=#6E6054>共 {_collegeFiltered.Count} 门，请输关键词筛选</color>", UiTheme.SmallLabelStyle);

            GUILayout.EndScrollView();
        }

        private void DrawStudyDetailWorkbench()
        {
            Role role = GameActions.GetMainRole();
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            if (role == null || study == null) return;

            _studyDetailScroll = GUILayout.BeginScrollView(_studyDetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            // 1. 学业与考场全局总控卡
            string stageStr = role.GradeState == 0 ? "小学" : (role.GradeState == 1 ? "初中" : "高中");
            GUILayout.Label($"学业与考场总控（{stageStr} | 总估分 {study.totalScore:F0} | 连学 {study.studyCntThisRound} 次）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全部在修科目拉满", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.MaxAllSelectedCourses();
            bool nextInfStep = UiTheme.DrawToggle(ModState.InfiniteExamSteps, "考试步数无限(99步)", GUILayout.Height(28f));
            if (nextInfStep != ModState.InfiniteExamSteps)
            {
                ModState.InfiniteExamSteps = nextInfStep;
                if (nextInfStep) Phase3Actions.SyncInfiniteExamStepsNow(silent: false);
                else ModState.SetStatus("考试步数无限已关闭（恢复正常步数扣减）", source: "考场");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"学习效率(302): <color=#217A4B>{role.GetAttr(302):F1}</color>", UiTheme.SmallLabelStyle, GUILayout.Width(136f));
            if (GUILayout.Button("+10", UiTheme.CompactButtonStyle, GUILayout.Width(48f), GUILayout.Height(26f))) { role.UpdateAttr(302, 10f); ModState.SetStatus($"学习效率 → {role.GetAttr(302):F1}", source: "学业"); }
            if (GUILayout.Button("+50", UiTheme.CompactButtonStyle, GUILayout.Width(48f), GUILayout.Height(26f))) { role.UpdateAttr(302, 50f); ModState.SetStatus($"学习效率 → {role.GetAttr(302):F1}", source: "学业"); }
            GUI.SetNextControlName("Input_Tab4Eff");
            _effInput = GUILayout.TextField(_effInput, UiTheme.TextFieldStyle, GUILayout.Width(58f));
            if (GUILayout.Button("设效率", UiTheme.CompactButtonStyle, GUILayout.Width(68f), GUILayout.Height(26f)))
            {
                if (float.TryParse(_effInput, out float v)) { role.SetAttr(302, v); ModState.SetStatus($"学习效率已设为 {role.GetAttr(302):F1}", source: "学业"); }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            if (GUILayout.Button("重置本回合连学 / 复习 / 作业计数器", UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                Phase2Actions.ResetRoundStudyCounters();
            GUILayout.EndVertical();

            // 2. 当前选中科目 / 大学选修课操作卡
            GUILayout.Space(6f);
            if (_selectedCourseId > 0)
            {
                int cid = _selectedCourseId;
                string cname = (Cfg.KnowledgeCfgMap != null && Cfg.KnowledgeCfgMap.TryGetValue(cid, out KnowledgeCfg kc)) ? kc.name : $"科#{cid}";
                bool selectedCourse = study.SelectedCourses != null && study.SelectedCourses.Contains(cid);
                int score = study.CourseDict != null && study.CourseDict.TryGetValue(cid, out CourseData cd) ? cd.score : 0;
                float single = study.GetAddProgressWhenStudySubject(cid, 0);

                GUILayout.Label($"当前选中主科：{cname} {(selectedCourse ? "[在修]" : "[未选]")}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"当前估分: <color=#236B9E>{score}</color>  |  单次学习进度: <color=#1F7A48>+{single:F1}</color>", UiTheme.LabelStyle);

                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("+100 进度", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) Phase2Actions.AddCourseProgress(cid, 100f);
                if (GUILayout.Button("+500 进度", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) Phase2Actions.AddCourseProgress(cid, 500f);
                if (GUILayout.Button("拉满本学段", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f))) Phase2Actions.MaxCourseCurrentStage(cid);
                GUILayout.EndHorizontal();

                GUILayout.Space(6f);
                GUILayout.Label("指定章节跳转（前序章节自动完成）", UiTheme.SmallLabelStyle);
                GUILayout.BeginHorizontal();
                string[] stageNames = { "小学", "初中", "高中" };
                for (int s = 0; s < 3; s++)
                {
                    if (GUILayout.Button(stageNames[s], _jumpStage == s ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f)))
                        _jumpStage = s;
                }
                GUILayout.Space(6f);
                GUILayout.Label("第", UiTheme.SmallLabelStyle, GUILayout.Width(18f));
                GUI.SetNextControlName("Input_Tab4Chapter");
                _jumpChapterInput = GUILayout.TextField(_jumpChapterInput, UiTheme.TextFieldStyle, GUILayout.Width(46f));
                GUILayout.Label("章", UiTheme.SmallLabelStyle, GUILayout.Width(18f));
                if (GUILayout.Button("跳至该章", UiTheme.CompactGreenButtonStyle, GUILayout.Width(88f), GUILayout.Height(26f)))
                {
                    if (int.TryParse(_jumpChapterInput, out int ch))
                        Phase2Actions.JumpCourseToChapter(cid, _jumpStage, ch);
                    else
                        ModState.SetStatus("请输入有效章节号(1~20)", isError: true, source: "学业");
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            else if (_selectedCollegeId > 0 && Cfg.KnowledgeTreeCfgMap != null && Cfg.KnowledgeTreeCfgMap.TryGetValue(_selectedCollegeId, out KnowledgeTreeCfg ktc))
            {
                bool finished = study.finishKnowledges != null && study.finishKnowledges.Contains(ktc.id);
                GUILayout.Label($"当前选中大学选修课：[{ktc.id}] {ktc.name}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"修读状态: {(finished ? "<color=#1F7A48>[已修完]</color>" : "<color=#6E6054>[未修]</color>")}  |  进度上限: {ktc.max:F0}", UiTheme.LabelStyle);
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                GUI.enabled = !finished;
                if (GUILayout.Button(finished ? "该门课已完成" : "解锁并学满此课程", finished ? UiTheme.CompactButtonStyle : UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                    Phase2Actions.UnlockAndLearnCollegeCourses(ktc.id);
                GUI.enabled = true;
                if (GUILayout.Button("一键解锁学满全部大学课", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                    Phase2Actions.UnlockAndLearnCollegeCourses(0);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
        }

        // =====================================================================
        // 模式 1：兴趣与专长（校园之星）
        // =====================================================================

        private void DrawSkillMasterList()
        {
            SkillData skillData = Singleton<RoleMgr>.Ins.GetSkillData();
            AchievementData achData = Singleton<RoleMgr>.Ins.GetAchievementData();
            int hobbyCap = Singleton<RoleMgr>.Ins.GetMaxHobbyCnt();
            int learnedCnt = skillData != null ? skillData.GetSkillCnt() : 0;

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab4Ach");
            string nextAchQ = GUILayout.TextField(_achQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextAchQ != _achQuery)
            {
                _achQuery = nextAchQ;
                _achDebounceUntil = Time.unscaledTime + 0.25f;
                _achPage = 0;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _achQuery = _appliedAchQuery = "";
                _achPage = 0;
                _achListReady = false;
            }
            GUILayout.EndHorizontal();

            if (!_achListReady || (_achQuery != _appliedAchQuery && Time.unscaledTime >= _achDebounceUntil))
                RefreshAchFilter(achData);

            int totalPages = Mathf.Max(1, (_achFiltered.Count + AchPageSize - 1) / AchPageSize);
            _achPage = Mathf.Clamp(_achPage, 0, totalPages - 1);

            // Tier 3: 专长库标题 + 已激活过滤 + 翻页
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#236B9E>专长库 {_achPage + 1}/{totalPages}</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            bool nextOnly = UiTheme.DrawToggle(_onlyActiveAch, "已激活", GUILayout.Width(112f), GUILayout.Height(22f));
            if (nextOnly != _onlyActiveAch)
            {
                _onlyActiveAch = nextOnly;
                _achPage = 0;
                _achListReady = false;
            }
            GUI.enabled = _achPage > 0;
            if (GUILayout.Button("◀", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _achPage--;
            GUI.enabled = _achPage < totalPages - 1;
            if (GUILayout.Button("▶", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _achPage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // Tier 4: 列表本体
            _skillMasterScroll = GUILayout.BeginScrollView(_skillMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            GUILayout.Label($"<color=#1F7A48>■ 已学兴趣 ({learnedCnt}/{hobbyCap}槽)</color>", UiTheme.SmallLabelStyle);
            if (skillData != null && skillData.skills != null && skillData.skills.Count > 0)
            {
                List<int> snap = new List<int>(skillData.skills);
                for (int i = 0; i < snap.Count; i++)
                {
                    int sid = snap[i];
                    string sname = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(sid, out SkillCfg sc)) ? sc.name : $"#{sid}";
                    int lv = skillData.GetSkillLvl(sid);
                    bool sel = (_selectedHobbySkillId == sid);
                    if (GUILayout.Button($"★ [{sid}] {sname}  Lv.{lv}", sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
                    {
                        _selectedHobbySkillId = sid;
                        _selectedAchId = -1;
                    }
                    GUILayout.Space(2f);
                }
            }
            else
            {
                GUILayout.Label("<color=#6E6054>  暂未学会兴趣技能</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.Space(6f);
            GUILayout.Label($"<color=#236B9E>■ 专长库 (共 {_achFiltered.Count} 项)</color>", UiTheme.SmallLabelStyle);

            int start = _achPage * AchPageSize;
            int end = Mathf.Min(_achFiltered.Count, start + AchPageSize);
            for (int i = start; i < end; i++)
            {
                AchievementCfg ac = _achFiltered[i];
                bool done = achData != null && achData.achievements != null && achData.achievements.TryGetValue(ac.id, out AchievementSubData s) && s != null && s.finish;
                bool sel = (_selectedAchId == ac.id);
                string mark = done ? " ✓" : "";
                if (GUILayout.Button($"[{ac.id}] {ac.name}{mark}", sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                {
                    _selectedAchId = ac.id;
                    _selectedHobbySkillId = -1;
                }
                GUILayout.Space(2f);
            }
            GUILayout.EndScrollView();
        }

        private void DrawSkillDetailWorkbench()
        {
            SkillData skillData = Singleton<RoleMgr>.Ins.GetSkillData();
            AchievementData achData = Singleton<RoleMgr>.Ins.GetAchievementData();
            int hobbyCap = Singleton<RoleMgr>.Ins.GetMaxHobbyCnt();
            int learnedCnt = skillData != null ? skillData.GetSkillCnt() : 0;

            _skillDetailScroll = GUILayout.BeginScrollView(_skillDetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            // 1. 兴趣与专长全局批量操作卡
            GUILayout.Label($"兴趣与专长总控（{learnedCnt}/{hobbyCap}槽 | 升级点 {(achData != null ? achData.restUpgradeCnt : 0)}）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("补满槽位", UiTheme.CompactButtonStyle, GUILayout.Height(26f))) Phase3Actions.UnlockAllHobbySkills();
            if (GUILayout.Button("已学全满级", UiTheme.CompactButtonStyle, GUILayout.Height(26f))) Phase3Actions.MaxAllLearnedSkills();
            if (GUILayout.Button("槽位+1", UiTheme.CompactButtonStyle, GUILayout.Height(26f))) Phase3Actions.IncreaseHobbySlotCap(1);
            if (GUILayout.Button(_showAddSkillDrawer ? "收起加技能 ▲" : "+ 加单个技能 ▼", _showAddSkillDrawer ? UiTheme.CompactActiveTabStyle : UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
                _showAddSkillDrawer = !_showAddSkillDrawer;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("一键点亮已学兴趣全专长(静默)", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
                Phase3Actions.ActivateAllZhuangchangSilently();
            if (GUILayout.Button("专长升级点 +10", UiTheme.CompactButtonStyle, GUILayout.Width(124f), GUILayout.Height(26f)))
                Phase3Actions.AddAchievementUpgradePoints(10);
            GUILayout.EndHorizontal();

            if (_showAddSkillDrawer)
            {
                GUILayout.Space(4f);
                DrawAddSingleSkillDrawer(skillData, learnedCnt, hobbyCap);
            }
            GUILayout.EndVertical();

            // 2. 当前选中项详情工作台
            GUILayout.Space(6f);
            if (_selectedHobbySkillId > 0 && skillData != null && skillData.HasSkill(_selectedHobbySkillId))
            {
                int sid = _selectedHobbySkillId;
                string sname = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(sid, out SkillCfg sc)) ? sc.name : $"技能#{sid}";
                SkillExpData expData = skillData.GetSkillExp(sid);
                int lv = expData != null ? expData.level : 0;
                float curExp = expData != null ? expData.exp : 0f;
                float nextExp = expData != null ? expData.GetNextExp() : 0f;
                CountSkillAchievements(achData, sid, out int actAchs, out int totalAchs);

                GUILayout.Label($"当前选中兴趣：<color=#236B9E>[{sid}]</color> {sname}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"当前等级: <color=#1F7A48>Lv.{lv}</color>  |  经验: <color=#B85D0E>{curExp:F0} / {nextExp:F0}</color>", UiTheme.LabelStyle);
                GUILayout.Label($"<color=#6E6054>关联专长进度: 已激活 {actAchs} / {totalAchs} 项</color>", UiTheme.SmallLabelStyle);
                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("升 1 级", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                    Phase3Actions.LevelUpSingleSkillByOne(sid);
                if (GUILayout.Button("经验等级拉满", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                    Phase3Actions.MaxSingleLearnedSkill(sid);
                if (UiTheme.DrawConfirmDangerButton($"tab4_forget_skill_{sid}", "遗忘该技能", 104f, compact: true, height: 28f, protectActionTag: "遗忘兴趣技能"))
                {
                    Phase3Actions.ForgetHobbySkill(sid);
                    _selectedHobbySkillId = -1;
                }
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            else if (_selectedAchId > 0 && Cfg.AchievementCfgMap != null && Cfg.AchievementCfgMap.TryGetValue(_selectedAchId, out AchievementCfg ac))
            {
                bool done = achData != null && achData.achievements != null && achData.achievements.TryGetValue(ac.id, out AchievementSubData s) && s != null && s.finish;
                string groupName = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(ac.group, out SkillCfg gsc)) ? gsc.name : $"组{ac.group}";

                GUILayout.Label($"当前选中专长：<color=#236B9E>[{ac.id}]</color> {ac.name}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"状态: {(done ? "<color=#1F7A48>[已激活]</color>" : "<color=#6E6054>[未激活]</color>")}  |  归属兴趣: {groupName}(组{ac.group})  |  等级要求: Lv.{ac.lv}", UiTheme.LabelStyle);
                GUILayout.Space(6f);
                if (done)
                {
                    if (GUILayout.Button("取消激活并卸载增益", UiTheme.CompactDangerButtonStyle, GUILayout.Width(168f), GUILayout.Height(28f)))
                        Phase3Actions.DeactivateSingleAchievement(ac.id);
                }
                else
                {
                    if (GUILayout.Button("立即激活该专长", UiTheme.CompactGreenButtonStyle, GUILayout.Width(148f), GUILayout.Height(28f)))
                        Phase3Actions.ActivateSingleAchievement(ac.id);
                }
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label("<color=#6E6054>请在左侧点选任意已学兴趣技能或专长条目进行操作。</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.EndScrollView();
        }

        private void DrawAddSingleSkillDrawer(SkillData skillData, int learnedCnt, int hobbyCap)
        {
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            List<SkillCfg> valid = Phase3Actions.GetValidPlayerSkills();
            List<SkillCfg> unlearned = new List<SkillCfg>();
            for (int i = 0; i < valid.Count; i++)
            {
                if (skillData == null || !skillData.HasSkill(valid[i].id))
                    unlearned.Add(valid[i]);
            }

            if (unlearned.Count == 0)
            {
                GUILayout.Label("<color=#217A4B>全部标准合法兴趣技能均已学会。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                bool hasSlot = learnedCnt < hobbyCap;
                GUILayout.Label(hasSlot ? "点击学习未解锁的标准合法兴趣：" : $"<color=#B85D0E>槽位已满 ({learnedCnt}/{hobbyCap})，请先点【槽位+1】或遗忘一项：</color>", UiTheme.SmallLabelStyle);
                for (int i = 0; i < unlearned.Count; i += 2)
                {
                    GUILayout.BeginHorizontal();
                    for (int j = i; j < Math.Min(i + 2, unlearned.Count); j++)
                    {
                        SkillCfg sc = unlearned[j];
                        GUI.enabled = hasSlot;
                        if (GUILayout.Button($"+ [{sc.id}] {sc.name}", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f)))
                        {
                            Phase3Actions.AddSingleHobbySkill(sc.id);
                            _selectedHobbySkillId = sc.id;
                            _selectedAchId = -1;
                        }
                        GUI.enabled = true;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();
        }

        private static void CountSkillAchievements(AchievementData achData, int skillId, out int active, out int total)
        {
            active = 0;
            total = 0;
            if (Cfg.AchievementCfgMap == null) return;
            foreach (var kv in Cfg.AchievementCfgMap)
            {
                if (kv.Value == null || kv.Value.group != skillId) continue;
                total++;
                if (achData != null && achData.achievements != null && achData.achievements.TryGetValue(kv.Key, out AchievementSubData sub) && sub != null && sub.finish)
                    active++;
            }
        }

        private void RefreshAchFilter(AchievementData achData)
        {
            _achListReady = true;
            _appliedAchQuery = _achQuery;
            _achFiltered.Clear();
            if (Cfg.AchievementCfgMap == null) return;
            foreach (var kv in Cfg.AchievementCfgMap)
            {
                AchievementCfg ac = kv.Value;
                if (ac == null) continue;
                if (_onlyActiveAch)
                {
                    bool done = achData != null && achData.achievements != null && achData.achievements.TryGetValue(ac.id, out AchievementSubData sub) && sub != null && sub.finish;
                    if (!done) continue;
                }
                string groupName = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(ac.group, out SkillCfg gsc)) ? gsc.name : "";
                string blob = $"{ac.id} {ac.name} {ac.group} {groupName}".ToLowerInvariant();
                if (GameActions.MatchesMultiKeyword(blob, _appliedAchQuery))
                    _achFiltered.Add(ac);
            }
            _achFiltered.Sort((a, b) => a.id.CompareTo(b.id));
        }

        private void RefreshCollegeFilter()
        {
            _collegeListReady = true;
            _appliedCollegeQuery = _collegeQuery;
            _collegeFiltered.Clear();
            if (Cfg.KnowledgeTreeCfgMap == null) return;
            foreach (var kv in Cfg.KnowledgeTreeCfgMap)
            {
                if (kv.Value.course != null && kv.Value.course.Contains(6))
                {
                    string blob = $"{kv.Key} {kv.Value.name}".ToLowerInvariant();
                    if (GameActions.MatchesMultiKeyword(blob, _appliedCollegeQuery))
                        _collegeFiltered.Add(kv.Value);
                }
            }
            _collegeFiltered.Sort((a, b) => a.id.CompareTo(b.id));
        }
    }
}
