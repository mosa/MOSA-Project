# TinyCoreLib vector-array metadata

The compiler expects its corlib to provide `System.Array+SZArrayHelper` and the nested `SZGenericArrayEnumerator<T>` when resolving single-dimensional zero-based arrays. TinyCoreLib provides their metadata shapes, but their array operations remain stubs; this does not implement array enumeration or make TinyCoreLib a production runtime.

Run the focused metadata integration test with:

```powershell
dotnet test Source\Mosa.Utility.UnitTests.xUnit\Mosa.Utility.UnitTests.xUnit.csproj --filter 'FullyQualifiedName~TinyCoreLibMetadataTests'
```

This test loads TinyCoreLib as the corlib and checks that a concrete vector array receives its generic collection interfaces and helper methods. The uncached type-signature fallback in the CLR metadata loader is also required; the same prerequisite is included in the companion trace-harness change.

Loading metadata is not the same as compiling or executing TinyCoreLib methods. Single-method compilation currently requires runtime startup types built for a compatible corlib; TinyCoreLib alone does not provide them.
