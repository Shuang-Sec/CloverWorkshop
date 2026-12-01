using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DeltaCrafter.Core.L0;

/// <summary>
/// 面向简体中文游戏 UI 的 CJK 异体/繁体/日文新字体规范化与不可见格式字符清洗（线程安全、零外部依赖）。
/// 根因：PP-OCRv5 多语种 CJK 字典（18,385 字）同时包含简体、繁体、日文新字体与康熙部首，
/// 实机 2560×1440 下会将「感知强化剂」「体能强化剂」输出为异体字「感知強化剂(U+5F37)」「体能強化剂」，
/// 导致精确配方匹配与关键词判定静默失败；另行情接口曾返回带零宽空格（U+200B）的物品名（如「.45 ACP Super\u200B」）。
/// 本工具仅规范化 CJK 汉字与部首区，严禁改动 ASCII、标点、小数点与「℃」等符号。
/// </summary>
internal static class CjkSimplifiedNormalizer
{
    private const uint LcmapSimplifiedChinese = 0x02000000;

    /// <summary>
    /// Windows LCMapStringEx(LCMAP_SIMPLIFIED_CHINESE) 不覆盖的常见日文新字体/异体汉字 → 标准简体汉字映射表
    /// （如 PP-OCRv5 字典内与简体形近的 産→产、黒→黑、戦→战、弾→弹、撃→击、薬→药、剤→剂 等）。
    /// </summary>
    private static readonly IReadOnlyDictionary<char, char> VariantToSimplified = new Dictionary<char, char>
    {
        ['強'] = '强',
        ['産'] = '产', ['黒'] = '黑', ['戦'] = '战', ['弾'] = '弹', ['撃'] = '击',
        ['薬'] = '药', ['剤'] = '剂', ['軽'] = '轻', ['鉄'] = '铁', ['気'] = '气',
        ['実'] = '实', ['単'] = '单', ['続'] = '续', ['価'] = '价', ['売'] = '卖',
        ['処'] = '处', ['増'] = '增', ['図'] = '图', ['帯'] = '带', ['満'] = '满',
        ['脳'] = '脑', ['蔵'] = '藏', ['観'] = '观', ['覚'] = '觉', ['読'] = '读',
        ['転'] = '转', ['鋭'] = '锐', ['録'] = '录', ['関'] = '关', ['険'] = '险',
        ['隠'] = '隐', ['雑'] = '杂', ['霊'] = '灵', ['顔'] = '颜', ['顕'] = '显',
        ['駆'] = '驱', ['験'] = '验', ['闘'] = '斗', ['黙'] = '默', ['竜'] = '龙',
        ['亀'] = '龟', ['対'] = '对', ['発'] = '发', ['変'] = '变', ['総'] = '总',
        ['専'] = '专', ['効'] = '效', ['広'] = '广', ['応'] = '应', ['圧'] = '压',
        ['壊'] = '坏', ['帰'] = '归', ['従'] = '从', ['抜'] = '拔', ['択'] = '择',
        ['拡'] = '扩', ['挙'] = '举', ['挿'] = '插', ['検'] = '检', ['様'] = '样',
        ['権'] = '权', ['歩'] = '步', ['済'] = '济', ['焼'] = '烧', ['営'] = '营',
        ['猟'] = '猎', ['獣'] = '兽', ['砕'] = '碎', ['経'] = '经', ['絵'] = '绘',
        ['聴'] = '听', ['訳'] = '译', ['賛'] = '赞', ['辺'] = '边', ['遅'] = '迟',
        ['鉱'] = '矿', ['銭'] = '钱', ['錬'] = '炼', ['頼'] = '赖', ['騒'] = '骚',
        ['髪'] = '发', ['齢'] = '龄', ['歯'] = '齿', ['駅'] = '站', ['伝'] = '传',
        ['児'] = '儿', ['両'] = '两', ['剣'] = '剑', ['労'] = '劳', ['励'] = '励',
        ['勧'] = '劝', ['勲'] = '勋', ['厳'] = '严', ['囲'] = '围', ['圏'] = '圈',
        ['塩'] = '盐', ['奨'] = '奖', ['嬢'] = '娘', ['巣'] = '巢', ['巻'] = '卷',
        ['庁'] = '厅', ['廃'] = '废', ['徳'] = '德', ['悩'] = '恼', ['悪'] = '恶',
        ['戯'] = '戏', ['払'] = '拂', ['拠'] = '据', ['捜'] = '搜', ['揺'] = '摇',
        ['摂'] = '摄', ['斉'] = '齐', ['暁'] = '晓', ['暦'] = '历', ['栄'] = '荣',
        ['桜'] = '樱', ['桟'] = '栈', ['歓'] = '欢', ['殴'] = '殴', ['殻'] = '壳',
        ['毎'] = '每', ['沢'] = '泽', ['浄'] = '净', ['浜'] = '滨', ['渋'] = '涩',
        ['渓'] = '溪', ['湾'] = '湾', ['湿'] = '湿', ['滝'] = '泷', ['漢'] = '汉',
        ['潤'] = '润', ['潰'] = '溃', ['為'] = '为', ['煙'] = '烟', ['独'] = '独',
        ['狭'] = '狭', ['献'] = '献', ['畳'] = '叠', ['疎'] = '疏', ['県'] = '县',
        ['砲'] = '炮', ['禍'] = '祸', ['稲'] = '稻', ['穀'] = '谷', ['穂'] = '穗',
        ['穏'] = '稳', ['穣'] = '穰', ['節'] = '节', ['粋'] = '粹', ['粛'] = '肃',
        ['糸'] = '丝', ['緑'] = '绿', ['緒'] = '绪', ['練'] = '练', ['縁'] = '缘',
        ['縄'] = '绳', ['縦'] = '纵', ['繊'] = '纤', ['罰'] = '罚', ['臓'] = '脏',
        ['舎'] = '舍', ['舗'] = '铺', ['艶'] = '艳', ['荘'] = '庄', ['薫'] = '薰',
        ['虜'] = '虏', ['蛍'] = '萤', ['蛮'] = '蛮', ['衛'] = '卫', ['覇'] = '霸',
        ['視'] = '视', ['覧'] = '览', ['諸'] = '诸', ['謹'] = '谨', ['譲'] = '让',
        ['豊'] = '丰', ['貫'] = '贯', ['貯'] = '贮', ['貿'] = '贸', ['賀'] = '贺',
        ['資'] = '资', ['賓'] = '宾', ['贈'] = '赠', ['輝'] = '辉', ['連'] = '连',
        ['週'] = '周', ['進'] = '进', ['遊'] = '游', ['運'] = '运', ['過'] = '过',
        ['達'] = '达', ['違'] = '违', ['遠'] = '远', ['適'] = '适', ['遷'] = '迁',
        ['選'] = '选', ['遺'] = '遗', ['還'] = '还', ['酔'] = '醉', ['醸'] = '酿',
        ['釈'] = '释', ['針'] = '针', ['釣'] = '钓', ['鈍'] = '钝', ['鈴'] = '铃',
        ['銀'] = '银', ['銃'] = '枪', ['銅'] = '铜', ['銘'] = '铭', ['鋳'] = '铸',
        ['鋼'] = '钢', ['錘'] = '锤', ['錠'] = '锭', ['錯'] = '错', ['鍋'] = '锅',
        ['鍛'] = '锻', ['鏡'] = '镜', ['鎖'] = '锁', ['陥'] = '陷', ['随'] = '随',
        ['難'] = '难', ['頻'] = '频', ['風'] = '风', ['飛'] = '飞', ['飲'] = '饮',
        ['飯'] = '饭', ['飼'] = '饲', ['飾'] = '饰', ['餅'] = '饼', ['養'] = '养',
        ['餓'] = '饿', ['館'] = '馆', ['馬'] = '马', ['駐'] = '驻', ['駒'] = '驹',
        ['驚'] = '惊', ['髄'] = '髓', ['魚'] = '鱼', ['鮮'] = '鲜', ['鳥'] = '鸟',
        ['鳴'] = '鸣', ['鶏'] = '鸡', ['鶴'] = '鹤', ['麺'] = '面',
    };

    /// <summary>移除零宽空格（U+200B）、零宽连接符、BOM（U+FEFF）等 Unicode 不可见格式控制符。</summary>
    internal static string StripFormatCharacters(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        bool hasFormat = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(text[i]) == UnicodeCategory.Format)
            {
                hasFormat = true;
                break;
            }
        }
        if (!hasFormat) return text;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(text[i]) != UnicodeCategory.Format)
                sb.Append(text[i]);
        }
        return sb.ToString();
    }

    /// <summary>
    /// 将输入文本中的繁体中文、日文新字体与康熙部首/CJK 兼容表意文字统一转换为标准简体中文，
    /// 同时原样保留全部 ASCII、数字、全角/半角标点与「℃」「×」等特殊符号。
    /// </summary>
    internal static string ToSimplified(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        bool hasCjk = false;
        bool hasCompatOrRadical = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= '\u2E80')
            {
                if (IsCjkRadicalOrCompat(c))
                {
                    hasCjk = true;
                    hasCompatOrRadical = true;
                }
                else if (IsCjkIdeograph(c))
                {
                    hasCjk = true;
                }
            }
        }
        if (!hasCjk) return text;

        string stage1 = hasCompatOrRadical ? NormalizeCjkRadicalsAndCompat(text) : text;
        string stage2 = MapTraditionalToSimplifiedViaWindows(stage1);
        return ApplyVariantOverrides(stage2);
    }

    private static bool IsCjkRadicalOrCompat(char c) =>
        (c >= '\u2E80' && c <= '\u2FDF') || (c >= '\uF900' && c <= '\uFAFF');

    private static bool IsCjkIdeograph(char c) =>
        (c >= '\u3400' && c <= '\u9FFF') || (c >= '\uF900' && c <= '\uFAFF');

    private static string NormalizeCjkRadicalsAndCompat(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsCjkRadicalOrCompat(c))
                sb.Append(c.ToString().Normalize(NormalizationForm.FormKC));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static string MapTraditionalToSimplifiedViaWindows(string src)
    {
        if (!OperatingSystem.IsWindows() || src.Length == 0)
            return src;
        int len = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, src, src.Length, null, 0, 0, 0, 0);
        if (len <= 0) return src;
        var buf = new char[len];
        int written = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, src, src.Length, buf, len, 0, 0, 0);
        return written > 0 ? new string(buf, 0, written) : src;
    }

    private static string ApplyVariantOverrides(string src)
    {
        StringBuilder? sb = null;
        for (int i = 0; i < src.Length; i++)
        {
            char c = src[i];
            if (VariantToSimplified.TryGetValue(c, out char mapped) && mapped != c)
            {
                sb ??= new StringBuilder(src.Length).Append(src, 0, i);
                sb.Append(mapped);
            }
            else if (sb is not null)
            {
                sb.Append(c);
            }
        }
        return sb is null ? src : sb.ToString();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(
        string? lpLocaleName,
        uint dwMapFlags,
        string lpSrcStr,
        int cchSrc,
        [Out] char[]? lpDestStr,
        int cchDest,
        nint lpVersionInformation,
        nint lpReserved,
        nint sortHandle);
}
