@{
    # Windows x64, Swift 6.3.3. The VC++ runtime is a system prerequisite.
    Libraries = @(
        '_FoundationICU.dll','BlocksRuntime.dll','dispatch.dll','Foundation.dll',
        'FoundationEssentials.dll','FoundationInternationalization.dll',
        'swift_Concurrency.dll','swift_RegexParser.dll','swift_StringProcessing.dll',
        'swiftCore.dll','swiftCRT.dll','swiftDispatch.dll','swiftWinSDK.dll'
    )
    Notices = @(
        'Dispatch-LICENSE.txt','Foundation-LICENSE.txt','ICU-LICENSE.txt',
        'Swift-LICENSE.txt','Unicode-LICENSE.txt','FoundationEssentials-LICENSE.txt'
    )
}
