namespace Measure.Scorer.Tests;

/// <summary>
/// Output of real runs on SDK 11.0.101 (paths shortened to /work), so the parsers are tested against what dotnet prints.
/// </summary>
internal static class SampleLogs
{
    /// <summary>dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo, clean build.</summary>
    internal const string BuildClean = """
  Determining projects to restore...
  All projects are up-to-date for restore.
  BikeRental.Domain -> /work/src/BikeRental.Domain/bin/Debug/net10.0/BikeRental.Domain.dll
  BikeRental.Application -> /work/src/BikeRental.Application/bin/Debug/net10.0/BikeRental.Application.dll
  BikeRental.Api -> /work/src/BikeRental.Api/bin/Debug/net10.0/BikeRental.Api.dll
  BikeRental.Tests -> /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:09.01
""";

    /// <summary>Same command, three CS0219 warnings. MSBuild prints each warning twice (inline and in the summary) and then the count once.</summary>
    internal const string BuildThreeWarnings = """
  Determining projects to restore...
  All projects are up-to-date for restore.
  BikeRental.Domain -> /work/src/BikeRental.Domain/bin/Debug/net10.0/BikeRental.Domain.dll
  BikeRental.Application -> /work/src/BikeRental.Application/bin/Debug/net10.0/BikeRental.Application.dll
  BikeRental.Api -> /work/src/BikeRental.Api/bin/Debug/net10.0/BikeRental.Api.dll
/work/tests/BikeRental.Tests/MoneyTests.cs(11,13): warning CS0219: The variable 'a' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
/work/tests/BikeRental.Tests/MoneyTests.cs(11,24): warning CS0219: The variable 'b' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
/work/tests/BikeRental.Tests/MoneyTests.cs(11,35): warning CS0219: The variable 'c' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
  BikeRental.Tests -> /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll

Build succeeded.

/work/tests/BikeRental.Tests/MoneyTests.cs(11,13): warning CS0219: The variable 'a' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
/work/tests/BikeRental.Tests/MoneyTests.cs(11,24): warning CS0219: The variable 'b' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
/work/tests/BikeRental.Tests/MoneyTests.cs(11,35): warning CS0219: The variable 'c' is assigned but its value is never used [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
    3 Warning(s)
    0 Error(s)

Time Elapsed 00:00:03.45
""";

    /// <summary>Same command, one compile error. The error is printed twice, like warnings.</summary>
    internal const string BuildCompileError = """
  Determining projects to restore...
  All projects are up-to-date for restore.
  BikeRental.Domain -> /work/src/BikeRental.Domain/bin/Debug/net10.0/BikeRental.Domain.dll
  BikeRental.Application -> /work/src/BikeRental.Application/bin/Debug/net10.0/BikeRental.Application.dll
  BikeRental.Api -> /work/src/BikeRental.Api/bin/Debug/net10.0/BikeRental.Api.dll
/work/tests/BikeRental.Tests/MoneyTests.cs(11,41): error CS0117: 'Money' does not contain a definition for 'RoundToCentz' [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]

Build FAILED.

/work/tests/BikeRental.Tests/MoneyTests.cs(11,41): error CS0117: 'Money' does not contain a definition for 'RoundToCentz' [/work/tests/BikeRental.Tests/BikeRental.Tests.csproj]
    0 Warning(s)
    1 Error(s)

Time Elapsed 00:00:03.23
""";

    /// <summary>dotnet test BikeRental.sln --no-build -tl:off -nologo --logger "console;verbosity=normal", all tests pass.</summary>
    internal const string TestAllPassed = """
Test run for /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll (.NETCoreApp,Version=v10.0)
A total of 1 test files matched the specified pattern.
Test Parallelization enabled for /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll (Workers: 18, Scope: MethodLevel)
  Passed RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero [2 ms]
  Passed GetUnknownRoute_NoEndpoint_ReturnsNotFoundProblem [797 ms]
  Passed CreateMember_WhitespaceName_ReturnsValidationProblem [798 ms]
  Passed CreateMember_NoBody_ReturnsBadRequestProblem ("Production") [797 ms]
  Passed CreateMember_EmptyName_ReturnsValidationProblem [803 ms]
  Passed CreateMember_MalformedJson_ReturnsBadRequestProblem [797 ms]
  Passed CreateMember_NoBody_ReturnsBadRequestProblem ("Development") [797 ms]
  Passed CreateMember_InvalidEmail_ReturnsValidationProblem [797 ms]
  Passed CreateMember_ValidRequest_ReturnsCreated [801 ms]
  Passed PriceFor_NinetyMinutes_ChargesHourlyPriceProRata [< 1 ms]
  Passed PriceFor_StartedMinute_ChargesWholeMinute [< 1 ms]
  Passed Return_OpenRental_SetsEndStationAndPrice [1 ms]
  Passed StartRental_UnknownMember_ReturnsNotFoundProblem [807 ms]
  Passed ListMembers_AfterCreatingMember_ContainsMember [819 ms]
  Passed ListStations_SeededDatabase_ReturnsSeededStations [18 ms]
  Passed StartRental_NonPositiveMemberId_ReturnsValidationProblem [831 ms]
  Passed StartAsync_AvailableBike_ReturnsOkWithRental [689 ms]
  Passed StartRental_BikeAlreadyRented_ReturnsConflict [837 ms]
  Passed ListRentals_AfterStartingRental_ContainsRental [829 ms]
  Passed StartRental_BikeAlreadyRented_ReturnsConflictProblem [843 ms]
  Passed StartRental_AvailableBike_TakesBikeOutOfStation [840 ms]
  Passed GetOpenApiDocument_StartRental_DescribesProblemResponses [850 ms]
  Passed GetOpenApiDocument_Default_DescribesAllRoutes [850 ms]

Test Run Successful.
Total tests: 23
     Passed: 23
 Total time: 2,2232 Seconds
""";

    /// <summary>Same command with one failing test.</summary>
    internal const string TestOneFailed = """
Test run for /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll (.NETCoreApp,Version=v10.0)
A total of 1 test files matched the specified pattern.
Test Parallelization enabled for /work/tests/BikeRental.Tests/bin/Debug/net10.0/BikeRental.Tests.dll (Workers: 18, Scope: MethodLevel)
  Failed RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero [8 ms]
  Error Message:
   Assertion failed. Expected values to differ.

notExpected: 4.17
actual:      4.17

Assert.AreNotEqual(4.17m, Money.RoundToCents(4.165m))
  Stack Trace:
     at BikeRental.Tests.MoneyTests.RoundToCents_HalfCentAmounts_RoundsHalfAwayFromZero() in /work/tests/BikeRental.Tests/MoneyTests.cs:line 11
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Passed CreateMember_InvalidEmail_ReturnsValidationProblem [516 ms]
  Passed CreateMember_MalformedJson_ReturnsBadRequestProblem [512 ms]
  Passed CreateMember_WhitespaceName_ReturnsValidationProblem [514 ms]
  Passed GetUnknownRoute_NoEndpoint_ReturnsNotFoundProblem [514 ms]
  Passed CreateMember_NoBody_ReturnsBadRequestProblem ("Production") [514 ms]
  Passed CreateMember_ValidRequest_ReturnsCreated [513 ms]
  Passed CreateMember_NoBody_ReturnsBadRequestProblem ("Development") [514 ms]
  Passed CreateMember_EmptyName_ReturnsValidationProblem [514 ms]
  Passed Return_OpenRental_SetsEndStationAndPrice [1 ms]
  Passed PriceFor_StartedMinute_ChargesWholeMinute [< 1 ms]
  Passed PriceFor_NinetyMinutes_ChargesHourlyPriceProRata [< 1 ms]
  Passed StartRental_UnknownMember_ReturnsNotFoundProblem [522 ms]
  Passed ListMembers_AfterCreatingMember_ContainsMember [537 ms]
  Passed ListStations_SeededDatabase_ReturnsSeededStations [18 ms]
  Passed StartRental_NonPositiveMemberId_ReturnsValidationProblem [542 ms]
  Passed StartAsync_AvailableBike_ReturnsOkWithRental [474 ms]
  Passed StartRental_BikeAlreadyRented_ReturnsConflict [556 ms]
  Passed StartRental_BikeAlreadyRented_ReturnsConflictProblem [556 ms]
  Passed ListRentals_AfterStartingRental_ContainsRental [541 ms]
  Passed StartRental_AvailableBike_TakesBikeOutOfStation [556 ms]
  Passed GetOpenApiDocument_StartRental_DescribesProblemResponses [562 ms]
  Passed GetOpenApiDocument_Default_DescribesAllRoutes [562 ms]

Test Run Failed.
Total tests: 23
     Passed: 22
     Failed: 1
 Total time: 1,0886 Seconds
""";
}
