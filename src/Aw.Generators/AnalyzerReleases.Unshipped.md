; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AWG001 | Aw.Registration | Error | Requires a concrete closed service class
AWG002 | Aw.Registration | Error | Requires implemented interfaces and consistent lifetimes
AWG003 | Aw.Registration | Error | Requires a concrete validator for the request
AWG004 | Aw.Registration | Error | Requires a Sindri handler matching the request and response
