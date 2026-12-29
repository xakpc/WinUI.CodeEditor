using System.Buffers;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;

namespace Xakpc.WinUI.CodeEditor.Syntax;

/// <summary>
/// Precomputed, lock-free grammar metadata, static RVA ASCII character tables,
/// SIMD SearchValues sets, and zero-hash keyword bitmasks for all built-in languages.
/// </summary>
internal static class SyntaxGrammars
{
    // ASCII 0..127 bit flags
    internal const byte FlagSpace = 1 << 0;
    internal const byte FlagDigit = 1 << 1;
    internal const byte FlagUpper = 1 << 2;
    internal const byte FlagLower = 1 << 3;
    internal const byte FlagUnderscore = 1 << 4;
    internal const byte FlagXmlName = 1 << 5;
    internal const byte FlagIdentStart = FlagUpper | FlagLower | FlagUnderscore;
    internal const byte FlagIdentPart = FlagIdentStart | FlagDigit;

    // Single-lookup dispatch class for LexCode (0=Skip, 1=Space, 2=Ident, 3=Digit, 4=Special)
    internal const byte ActSkip = 0;
    internal const byte ActSpace = 1;
    internal const byte ActIdent = 2;
    internal const byte ActDigit = 3;
    internal const byte ActSpecial = 4;

    internal static ReadOnlySpan<byte> CodeDispatch =>
    [
        // 0x00..0x0F (\t \n \v \f \r = Space)
        0, 0, 0, 0, 0, 0, 0, 0, 0, ActSpace, ActSpace, ActSpace, ActSpace, ActSpace, 0, 0,
        // 0x10..0x1F
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        // 0x20..0x2F: ' ' ! " # $ % & ' ( ) * + , - . /
        ActSpace, ActSkip, ActSpecial, ActSpecial, ActSpecial, ActSkip, ActSkip, ActSpecial,
        ActSkip, ActSkip, ActSkip, ActSkip, ActSkip, ActSpecial, ActSpecial, ActSpecial,
        // 0x30..0x3F: '0'..'9' : ; < = > ?
        ActDigit, ActDigit, ActDigit, ActDigit, ActDigit, ActDigit, ActDigit, ActDigit, ActDigit, ActDigit,
        ActSkip, ActSkip, ActSpecial, ActSkip, ActSkip, ActSkip,
        // 0x40..0x4F: '@' 'A'..'O'
        ActSpecial,
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        // 0x50..0x5F: 'P'..'Z' [ \ ] ^ '_'
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        ActIdent, ActIdent, ActIdent,
        ActSkip, ActSkip, ActSkip, ActSkip, ActIdent,
        // 0x60..0x6F: '`' 'a'..'o'
        ActSpecial,
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        // 0x70..0x7F: 'p'..'z' { | } ~ DEL
        ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent, ActIdent,
        ActIdent, ActIdent, ActIdent,
        ActSkip, ActSkip, ActSkip, ActSkip, ActSkip
    ];

    // Static RVA data segment table (zero heap allocation, zero static ctor overhead).
    internal static ReadOnlySpan<byte> Ascii =>
    [
        // 0x00..0x0F
        0, 0, 0, 0, 0, 0, 0, 0, 0, FlagSpace, FlagSpace, FlagSpace, FlagSpace, FlagSpace, 0, 0,
        // 0x10..0x1F
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        // 0x20..0x2F: ' ' ! " # $ % & ' ( ) * + , - . /
        FlagSpace, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, FlagXmlName, FlagXmlName, 0,
        // 0x30..0x3F: '0'..'9' : ; < = > ?
        FlagDigit | FlagXmlName, FlagDigit | FlagXmlName, FlagDigit | FlagXmlName, FlagDigit | FlagXmlName,
        FlagDigit | FlagXmlName, FlagDigit | FlagXmlName, FlagDigit | FlagXmlName, FlagDigit | FlagXmlName,
        FlagDigit | FlagXmlName, FlagDigit | FlagXmlName, FlagXmlName, 0, 0, 0, 0, 0,
        // 0x40..0x4F: '@' 'A'..'O'
        FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        // 0x50..0x5F: 'P'..'Z' [ \ ] ^ '_'
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        FlagUpper | FlagXmlName, FlagUpper | FlagXmlName, FlagUpper | FlagXmlName,
        0, 0, 0, 0, FlagUnderscore | FlagXmlName,
        // 0x60..0x6F: '`' 'a'..'o'
        0,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        // 0x70..0x7F: 'p'..'z' { | } ~ DEL
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        FlagLower | FlagXmlName, FlagLower | FlagXmlName, FlagLower | FlagXmlName,
        0, 0, 0, 0, 0
    ];

    // Precompiled SIMD SearchValues sets
    internal static readonly SearchValues<char> XmlTagStateTriggers = SearchValues.Create('>', '"', '\'');

    internal sealed class Grammar
    {
        public required SyntaxLanguage Language { get; init; }
        public required FrozenDictionary<string, TokenClass> Keywords { get; init; }
        public required ulong KeywordLengthMask { get; init; }
        public required ulong FirstLowerMask { get; init; }
        public required ulong FirstUpperMask { get; init; }
        public SearchValues<char>? StateTriggers { get; init; }
        public bool HasCrossLineState { get; init; }
        public bool SlashLineComment { get; init; }
        public bool BlockComments { get; init; }
        public bool NestedBlockComments { get; init; }
        public bool HashComment { get; init; }
        public bool HashPreprocessor { get; init; }
        public bool DoubleDashComment { get; init; }
        public bool SingleQuoteStrings { get; init; }
        public bool BackslashEscapes { get; init; }
        public bool DoubledSingleQuoteEscapes { get; init; }
        public bool BacktickTemplateStrings { get; init; }
        public bool BacktickEscapesInTemplate { get; init; }
        public bool DollarVariables { get; init; }
        public bool DashedIdentifiers { get; init; }
        public bool IdentifierHeuristics { get; init; }
        public bool DigitSeparators { get; init; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryClassifyKeyword(ReadOnlySpan<char> word, out TokenClass kind)
        {
            int len = word.Length;
            if ((uint)len < 64u && ((KeywordLengthMask >> len) & 1UL) != 0)
            {
                char c0 = word[0];
                ulong firstHit;
                if ((uint)(c0 - 'a') < 26u)
                    firstHit = (FirstLowerMask >> (c0 - 'a')) & 1UL;
                else if ((uint)(c0 - 'A') < 26u)
                    firstHit = (FirstUpperMask >> (c0 - 'A')) & 1UL;
                else
                    firstHit = 0;

                if (firstHit != 0 && Keywords.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(word, out kind))
                    return true;
            }

            kind = TokenClass.Text;
            return false;
        }
    }

    private static readonly Grammar?[] Table = BuildTable();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Grammar For(SyntaxLanguage language)
    {
        uint idx = (uint)language;
        return idx < (uint)Table.Length && Table[idx] is { } g ? g : Table[(int)SyntaxLanguage.Shell]!;
    }

    private const string CommonControl =
        "if else for while do switch case default break continue return throw try catch finally goto";

    private static Grammar Build(
        SyntaxLanguage language,
        string controlKeywords,
        string keywords,
        bool caseInsensitive = false,
        bool slashLineComment = true,
        bool blockComments = true,
        bool nestedBlockComments = false,
        bool hashComment = false,
        bool hashPreprocessor = false,
        bool doubleDashComment = false,
        bool singleQuoteStrings = false,
        bool backslashEscapes = true,
        bool doubledSingleQuoteEscapes = false,
        bool backtickTemplateStrings = false,
        bool backtickEscapesInTemplate = false,
        bool dollarVariables = false,
        bool dashedIdentifiers = false,
        bool identifierHeuristics = true,
        bool digitSeparators = false,
        bool hasCrossLineState = true,
        string? stateTriggerChars = null,
        string? types = null)
    {
        var comparer = caseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var map = new Dictionary<string, TokenClass>(comparer);
        ulong lenMask = 0;
        ulong lowerMask = 0;
        ulong upperMask = 0;

        void AddWords(string list, TokenClass role)
        {
            foreach (var word in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                map[word] = role;
                if (word.Length < 64) lenMask |= 1UL << word.Length;
                char c0 = word[0];
                if (caseInsensitive)
                {
                    int bit = (c0 | 0x20) - 'a';
                    if ((uint)bit < 26u)
                    {
                        lowerMask |= 1UL << bit;
                        upperMask |= 1UL << bit;
                    }
                }
                else if ((uint)(c0 - 'a') < 26u)
                {
                    lowerMask |= 1UL << (c0 - 'a');
                }
                else if ((uint)(c0 - 'A') < 26u)
                {
                    upperMask |= 1UL << (c0 - 'A');
                }
            }
        }

        // Add normal keywords first so control keywords win any overlap (matching original order).
        AddWords(keywords, TokenClass.Keyword);
        AddWords(controlKeywords, TokenClass.ControlKeyword);
        if (types is not null) AddWords(types, TokenClass.Type);

        return new Grammar
        {
            Language = language,
            Keywords = map.ToFrozenDictionary(comparer),
            KeywordLengthMask = lenMask,
            FirstLowerMask = lowerMask,
            FirstUpperMask = upperMask,
            StateTriggers = stateTriggerChars is not null ? SearchValues.Create(stateTriggerChars) : null,
            HasCrossLineState = hasCrossLineState,
            SlashLineComment = slashLineComment,
            BlockComments = blockComments,
            NestedBlockComments = nestedBlockComments,
            HashComment = hashComment,
            HashPreprocessor = hashPreprocessor,
            DoubleDashComment = doubleDashComment,
            SingleQuoteStrings = singleQuoteStrings,
            BackslashEscapes = backslashEscapes,
            DoubledSingleQuoteEscapes = doubledSingleQuoteEscapes,
            BacktickTemplateStrings = backtickTemplateStrings,
            BacktickEscapesInTemplate = backtickEscapesInTemplate,
            DollarVariables = dollarVariables,
            DashedIdentifiers = dashedIdentifiers,
            IdentifierHeuristics = identifierHeuristics,
            DigitSeparators = digitSeparators
        };
    }

    private static Grammar?[] BuildTable()
    {
        int count = Enum.GetValues<SyntaxLanguage>().Length;
        var table = new Grammar?[count];

        table[(int)SyntaxLanguage.CSharp] = Build(
            SyntaxLanguage.CSharp,
            CommonControl + " foreach in await yield when",
            "abstract as base bool byte char checked class const decimal delegate double enum event explicit extern false fixed float implicit int interface internal is lock long namespace new null object operator out override params private protected public readonly ref sbyte sealed short sizeof stackalloc static string struct this true typeof uint ulong unchecked unsafe ushort using virtual void volatile var dynamic async get set init value record required file global nameof where select from orderby group into let join on equals by ascending descending not and or with scoped nint nuint partial add remove alias managed unmanaged notnull args",
            hashPreprocessor: true,
            stateTriggerChars: "/\"'@$");

        table[(int)SyntaxLanguage.JavaScript] = Build(
            SyntaxLanguage.JavaScript,
            CommonControl + " of in await yield",
            "var let const function class extends new this super null undefined true false typeof instanceof void delete import export from as default async static get set interface type enum implements private public protected readonly declare namespace module abstract keyof infer is any unknown never string number boolean symbol bigint object satisfies",
            singleQuoteStrings: true,
            backtickTemplateStrings: true,
            backtickEscapesInTemplate: true,
            stateTriggerChars: "/\"'`");

        table[(int)SyntaxLanguage.Java] = Build(
            SyntaxLanguage.Java,
            CommonControl + " when",
            "abstract boolean byte char class const double enum extends final float implements import instanceof int interface long native new null package private protected public short static strictfp super synchronized this throws transient true false void volatile var val fun object companion data sealed override open internal lateinit suspend let struct func init self import protocol extension guard",
            stateTriggerChars: "/\"'");

        table[(int)SyntaxLanguage.Cpp] = Build(
            SyntaxLanguage.Cpp,
            CommonControl + " co_await co_return co_yield",
            "auto bool char class const constexpr consteval delete double enum explicit extern false float friend inline int long mutable namespace new noexcept nullptr operator private protected public register short signed sizeof static static_cast dynamic_cast reinterpret_cast const_cast struct template this true typedef typename union unsigned using virtual void volatile override final",
            hashPreprocessor: true,
            digitSeparators: true,
            stateTriggerChars: "/\"'");

        table[(int)SyntaxLanguage.Go] = Build(
            SyntaxLanguage.Go,
            "if else for switch case default break continue return goto fallthrough select defer go range",
            "package import func var const type struct interface map chan nil true false iota bool byte rune int int8 int16 int32 int64 uint uint8 uint16 uint32 uint64 float32 float64 string error any",
            backtickTemplateStrings: true,
            backtickEscapesInTemplate: false,
            stateTriggerChars: "/\"'`");

        table[(int)SyntaxLanguage.Rust] = Build(
            SyntaxLanguage.Rust,
            "if else for while loop match break continue return in await",
            "as async const crate dyn enum extern false fn impl let mod move mut pub ref self Self static struct super trait true type unsafe use where i8 i16 i32 i64 i128 isize u8 u16 u32 u64 u128 usize f32 f64 bool char str",
            nestedBlockComments: true,
            stateTriggerChars: "/\"'");

        table[(int)SyntaxLanguage.Python] = Build(
            SyntaxLanguage.Python,
            "if elif else for while break continue return raise try except finally with yield await pass match case",
            "and as assert async class def del from global import in is lambda nonlocal not or None True False self",
            slashLineComment: false,
            blockComments: false,
            hashComment: true,
            singleQuoteStrings: true,
            stateTriggerChars: "#\"'");

        table[(int)SyntaxLanguage.Sql] = Build(
            SyntaxLanguage.Sql,
            "if else begin end while return case when then",
            "select from where and or not insert into values update set delete create alter drop table view index procedure function trigger as on join inner left right outer full cross group by order having distinct top limit offset union all exists in is null like between declare with primary key foreign references default constraint int bigint varchar nvarchar char text datetime date bit decimal float uniqueidentifier go exec execute merge output asc desc count sum avg min max cast convert coalesce isnull",
            caseInsensitive: true,
            slashLineComment: false,
            doubleDashComment: true,
            singleQuoteStrings: true,
            backslashEscapes: false,
            doubledSingleQuoteEscapes: true,
            identifierHeuristics: false,
            stateTriggerChars: "-/'\"");

        table[(int)SyntaxLanguage.PowerShell] = Build(
            SyntaxLanguage.PowerShell,
            "if elseif else foreach for while do until switch break continue return throw try catch finally trap exit",
            "function param begin process end filter class enum using module in",
            caseInsensitive: true,
            slashLineComment: false,
            blockComments: false,
            hashComment: true,
            singleQuoteStrings: true,
            backslashEscapes: false,
            doubledSingleQuoteEscapes: true,
            dollarVariables: true,
            dashedIdentifiers: true,
            identifierHeuristics: false,
            stateTriggerChars: "#<'\"");

        table[(int)SyntaxLanguage.Shell] = Build(
            SyntaxLanguage.Shell,
            "if then else elif fi for while until do done case esac in return exit break continue",
            "function local export readonly declare set unset echo source true false FROM RUN CMD COPY ADD ENV ARG WORKDIR ENTRYPOINT EXPOSE USER LABEL VOLUME",
            slashLineComment: false,
            blockComments: false,
            hashComment: true,
            singleQuoteStrings: true,
            backslashEscapes: true,
            dollarVariables: true,
            identifierHeuristics: false,
            hasCrossLineState: false);

        table[(int)SyntaxLanguage.Blood] = Build(
            SyntaxLanguage.Blood,
            "if else match loop while for in continue return break try catch defer errdefer provide",
            "fn struct enum trait impl service layer bundle type test prop namespace pub priv mut move view linear shareable extern default dyn let const requires ensures needs fails where from is assert fail quote true false",
            blockComments: false,
            types: "bool str u8 u16 u32 u64 i8 i16 i32 i64 f16 f32 f64");

        return table;
    }
}
