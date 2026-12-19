using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Infrastructure.Parsing;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Parsing;

[Trait("Lane", "unit")]
public sealed class TypeScriptParserContractTests : SymbolParserContract
{
    protected override ISymbolParser CreateParser() => new TypeScriptParser();

    protected override string HandledPath => "src/a.tsx";
}
