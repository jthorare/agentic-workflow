using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Infrastructure.Parsing;

namespace Aw.CodeIndex.Tests.Parsing;

public sealed class TypeScriptParserTests
{
    private static readonly TypeScriptParser _parser = new();

    private static ParseOutcome Parse(string text, TypeScriptParser? parser = null) =>
        (parser ?? _parser).Parse("src/a.tsx", text, TestContext.Current.CancellationToken).Value;

    private static IReadOnlyList<ParsedSymbol> Symbols(string text) => Parse(text).Symbols;

    private static ParsedSymbol Symbol(string text, string qualified) => Symbols(text).Single(s => s.Qualified == qualified);

    [Theory, Trait("Lane", "unit")]
    [InlineData("src/a.ts", true)]
    [InlineData("src/a.tsx", true)]
    [InlineData("src/a.js", true)]
    [InlineData("src/A.JSX", true)]
    [InlineData("src/a.d.ts", false)]
    [InlineData("dist/a.min.js", false)]
    [InlineData("src/a.cs", false)]
    [InlineData("src/a.ts.txt", false)]
    public void It_handles_script_files_and_not_declaration_files(string path, bool expected) => Assert.Equal(expected, _parser.Handles(path));

    [Fact, Trait("Lane", "unit")]
    public void A_function_has_its_name_arity_one_based_span_and_export_flag()
    {
        const string text = """
            import { x } from './x';

            export async function total<T>(
                items: Array<T>,
                tax = 0,
            ): Promise<number> {
                return items.length + tax;
            }

            function hidden(a: Map<string, number>) { return a; }
            """;

        var total = Symbol(text, "total");
        var hidden = Symbol(text, "hidden");

        Assert.Equal((SymbolKind.Function, 2, 3, 8, true), (total.Kind, total.Arity, total.StartLine, total.EndLine, total.Exported));
        Assert.StartsWith("export async function total<T>(", total.Signature, StringComparison.Ordinal);
        Assert.Equal((1, false, 10), (hidden.Arity, hidden.Exported, hidden.StartLine));
    }

    [Fact, Trait("Lane", "unit")]
    public void Exported_const_arrows_components_and_hooks_are_symbols()
    {
        const string text = """
            export const slugify = (value: string): string => value.trim().toLowerCase();

            export const Badge = ({ label, tone }: Props) => {
                return <span className={tone}>{label}</span>;
            };

            export const useCounter = (start = 0) => {
                const [n, setN] = useState(start);
                return { n, inc: () => setN(n + 1) };
            };

            const one = x => x + 1, two = function (y) { return y; };
            """;

        var symbols = Symbols(text).ToDictionary(s => s.Qualified, StringComparer.Ordinal);

        Assert.Equal(["Badge", "one", "slugify", "two", "useCounter"], symbols.Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.All(symbols.Values, s => Assert.Equal(SymbolKind.Lambda, s.Kind));
        Assert.Equal((1, true, 1, 1), (symbols["slugify"].Arity, symbols["slugify"].Exported, symbols["slugify"].StartLine, symbols["slugify"].EndLine));
        Assert.Equal((1, 3, 5), (symbols["Badge"].Arity, symbols["Badge"].StartLine, symbols["Badge"].EndLine));
        Assert.Equal((1, false), (symbols["one"].Arity, symbols["one"].Exported));
        Assert.Equal(1, symbols["two"].Arity);
        Assert.Equal(7, symbols["useCounter"].StartLine);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_component_wrapped_in_memo_or_forward_ref_is_a_symbol()
    {
        const string text = """
            export const Row = React.memo(function Row(props: Props) {
                return <tr>{props.children}</tr>;
            });

            export const Cell = forwardRef<HTMLDivElement, Props>((props, ref) => <div ref={ref} />);

            export const plain = createThing(config);

            export const handler = useCallback(async (id: string) => { await go(id); }, []);

            export const names = people.filter((p) => p.ok).map((p) => p.name);
            """;

        Assert.Equal(["Cell", "Row", "handler"], Symbols(text).Select(s => s.Qualified).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal((1, 3), (Symbol(text, "Row").Arity, Symbol(text, "Row").EndLine));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_signature_with_no_body_and_no_semicolon_does_not_take_the_next_member()
    {
        const string text = """
            abstract class A {
                abstract area(): number
                bar() { return 1; }
            }
            """;

        Assert.Equal(["A", "A.bar"], Symbols(text).Select(s => s.Qualified), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_slash_after_a_closing_brace_in_jsx_is_division_not_a_regex()
    {
        const string text = """
            export const Count = () => <p>{done}/{total}</p>;
            export const Next = () => 1;
            """;

        Assert.Equal(["Count", "Next"], Symbols(text).Select(s => s.Qualified), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Many_unmatched_angle_brackets_cost_work_in_proportion_to_their_number()
    {
        static long Steps(int count)
        {
            var text = "class A extends B " + string.Concat(Enumerable.Repeat("< ", count)) + "{ m() {} }";
            var code = new TsCode(text, new TsScanner(text, CancellationToken.None).Run(), ParseLimits.Default.MaxDepth);
            _ = new TsFinder(code, ParseLimits.Default, CancellationToken.None).Run();
            return code.AngleSteps;
        }

        var small = Steps(50_000);
        var large = Steps(200_000);

        Assert.True(large <= small * 5, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"50k angles took {small} steps, 200k took {large}"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_default_export_is_named_default()
    {
        Assert.Equal(["default"], Symbols("export default function (a, b) { return a + b; }").Select(s => s.Qualified), StringComparer.Ordinal);
        Assert.Equal(["default"], Symbols("export default async () => { await go(); };").Select(s => s.Qualified), StringComparer.Ordinal);
        Assert.Equal(["Page"], Symbols("export default function Page() { return null; }").Select(s => s.Qualified), StringComparer.Ordinal);
        Assert.Empty(Symbols("export default { a: 1 };"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_class_has_methods_a_constructor_accessors_arrow_properties_and_base_types()
    {
        const string text = """
            export class Cart extends Base<Item> implements Disposable, Other {
                private items: Item[] = [];
                static count = 0;

                constructor(private readonly store: Store, id: string) {
                    super();
                }

                get size(): number { return this.items.length; }

                async add(item: Item): Promise<void> {
                    this.items.push(item);
                }

                private remove = (id: string) => { this.items = this.items.filter(i => i.id !== id); };

                static create() { return new Cart(defaultStore, 'x'); }

                abstract area(): number;
            }
            """;

        var symbols = Symbols(text).ToDictionary(s => s.Qualified, StringComparer.Ordinal);

        Assert.Equal(["Cart", "Cart.add", "Cart.constructor", "Cart.create", "Cart.remove", "Cart.size"], symbols.Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(SymbolKind.Class, symbols["Cart"].Kind);
        Assert.Equal((SymbolKind.Constructor, 2), (symbols["Cart.constructor"].Kind, symbols["Cart.constructor"].Arity));
        Assert.Equal(SymbolKind.Accessor, symbols["Cart.size"].Kind);
        Assert.Equal((SymbolKind.Method, true), (symbols["Cart.add"].Kind, symbols["Cart.add"].Exported));
        Assert.False(symbols["Cart.remove"].Exported);
        Assert.Equal(["Base", "Disposable", "Other"], symbols["Cart"].CallSites.Where(c => c.Kind == EdgeKind.Inherits).Select(c => c.Name), StringComparer.Ordinal);
        Assert.Empty(symbols["Cart"].Tokens);
        Assert.NotEmpty(symbols["Cart.add"].Tokens);
    }

    [Fact, Trait("Lane", "unit")]
    public void Interfaces_types_enums_overloads_and_plain_statements_are_no_symbols()
    {
        const string text = """
            export interface Props { onClick(): void; label: string }
            export type Fn = (a: number) => number;
            export type Union =
                | 'a'
                | 'b';
            export enum Mode { A, B }
            export function over(a: string): string;
            export function over(a: number): number;
            export function over(a: any) { return a; }
            export { over as other };
            const config = { run() { return 1; } };
            setup();
            """;

        Assert.Equal(["over"], Symbols(text).Select(s => s.Qualified), StringComparer.Ordinal);
        Assert.Equal(9, Symbols(text).Single().StartLine);
    }

    [Fact, Trait("Lane", "unit")]
    public void Call_sites_read_names_receivers_and_argument_counts_by_shape()
    {
        const string text = """
            class Svc {
                run(a: number) {
                    this.load(a, 2);
                    const r = repo.find(a);
                    const m = Promise.all([x, y]);
                    return new Thing(a).go?.();
                }
            }
            function free() { return helper(1)(2) + obj.a.b(); }
            """;

        var run = Symbol(text, "Svc.run").CallSites.Select(c => (c.Name, c.Arity, c.Receiver, c.Line)).ToList();
        var free = Symbol(text, "free").CallSites.Select(c => (c.Name, c.Receiver)).ToList();

        Assert.Equal([("load", 2, "this", 3), ("find", 1, "other", 4), ("all", 1, "type:Promise", 5), ("Thing", 1, "type:Thing", 6)], run);
        Assert.Equal([("helper", "this"), ("b", "other")], free);
    }

    [Fact, Trait("Lane", "unit")]
    public void Renamed_variables_and_a_missing_export_keep_the_shape_but_other_logic_does_not()
    {
        const string one = "export function sum(items: Item[]) { let t = 0; for (const i of items) { if (i.ok) { t += i.price * 2; } } return t; }";
        const string two = "function total(rows: Row[]) { let acc = 0; for (const r of rows) { if (r.live) { acc += r.cost * 9; } } return acc; }";
        const string three = "function total(rows: Row[]) { let acc = 0; for (const r of rows) { if (r.live) { acc -= r.cost * 9; } } return acc; }";

        Assert.Equal(Symbol(one, "sum").ShapeHash, Symbol(two, "total").ShapeHash);
        Assert.NotEqual(Symbol(one, "sum").ShapeHash, Symbol(three, "total").ShapeHash, StringComparer.Ordinal);
        Assert.Equal(Symbol(one, "sum").Tokens, Symbol(two, "total").Tokens, StringComparer.Ordinal);
        Assert.Contains("id", Symbol(one, "sum").Tokens, StringComparer.Ordinal);
        Assert.Contains("lit", Symbol(one, "sum").Tokens, StringComparer.Ordinal);
        Assert.DoesNotContain("sum", Symbol(one, "sum").Tokens, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Complexity_counts_decisions_and_short_circuits()
    {
        const string text = "function f(a, b) { if (a && b) { return a ?? b; } for (const x of a) { while (x) { x = x ? 0 : 1; } } return 0; }";

        Assert.Equal(7, Symbol(text, "f").Complexity);
    }

    [Fact, Trait("Lane", "unit")]
    public void Strings_templates_regexes_comments_and_jsx_text_do_not_hide_the_next_symbol()
    {
        const string text = """
            // it's a comment with a ` backtick and { brace
            export const a = () => `x ${fn(`nested ${1}`)} }` + "}" + '{';
            export const b = () => /[}\]]+\/x/g.test("a") ? 1 : 2 / 3;
            export const Page = () => (
                <p>Don't break { ' } ' }</p>
            );
            /* } */
            export function last() { return 1; }
            """;

        Assert.Equal(["Page", "a", "b", "last"], Symbols(text).Select(s => s.Qualified).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(8, Symbol(text, "last").StartLine);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_symbol_nested_in_a_function_belongs_to_that_function()
    {
        const string text = "export function outer() { const inner = () => 1; function deep() { return 2; } return inner() + deep(); }";

        Assert.Equal(["outer"], Symbols(text).Select(s => s.Qualified), StringComparer.Ordinal);
        Assert.Equal(["inner", "deep"], Symbol(text, "outer").CallSites.Select(c => c.Name), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_namespace_block_qualifies_its_members()
        => Assert.Equal(["Util.f"], Symbols("export namespace Util { export function f() { return 1; } }").Select(s => s.Qualified), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void A_tree_nested_past_the_depth_cap_is_skipped_too_deep()
    {
        var text = "function f() { return " + new string('(', 200) + "1" + new string(')', 200) + "; }";

        var outcome = Parse(text, new TypeScriptParser(ParseLimits.Default with { MaxDepth = 50 }));

        Assert.Equal("too-deep", outcome.Skip);
        Assert.Empty(outcome.Symbols);
    }

    [Fact, Trait("Lane", "unit")]
    public void More_symbols_or_call_sites_than_the_ceiling_is_skipped_with_its_own_word()
    {
        Assert.Equal("too-many-symbols", Parse("function a() {} function b() {} function c() {}", new TypeScriptParser(ParseLimits.Default with { MaxSymbols = 2 })).Skip);
        Assert.Equal("too-many-call-sites", Parse("function a() { x(); y(); z(); }", new TypeScriptParser(ParseLimits.Default with { MaxCallSites = 2 })).Skip);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_parse_past_its_time_limit_is_skipped_timeout()
        => Assert.Equal("timeout", Parse("function a() {}", new TypeScriptParser(ParseLimits.Default with { TimeLimit = TimeSpan.Zero })).Skip);

    [Fact, Trait("Lane", "unit")]
    public void A_cancelled_caller_gets_the_cancellation_and_not_a_skip()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => _parser.Parse("src/a.ts", "function a() {}", cancelled.Token));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_large_file_of_many_symbols_parses_in_one_pass()
    {
        var text = string.Join('\n', Enumerable.Range(0, 5_000).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"export const f{i} = (a: number) => {{ return g(a) + {i}; }};")));

        var outcome = Parse(text);

        Assert.Null(outcome.Skip);
        Assert.Equal(5_000, outcome.Symbols.Count);
    }
}
