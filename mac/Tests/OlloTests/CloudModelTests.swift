import Foundation
import Testing
@testable import Ollo

/// The opt-in cloud model's settings, as the server is handed them: off unless chosen and agreed to, one host only, and
/// the key only ever on stdin.
@Suite struct CloudModelTests {
    @Test func offByDefault_givesTheServerNoCloudArguments() {
        #expect(CloudSettings.arguments(provider: nil, url: nil, model: nil, decisionModel: nil, embeddingModel: nil, consent: nil).isEmpty)
        #expect(CloudSettings.arguments(provider: .anthropic, url: nil, model: nil, decisionModel: nil, embeddingModel: nil, consent: nil).isEmpty,
                "chosen but never agreed to: still off")
    }

    @Test func agreedTo_givesTheProviderAndTheDay_neverTheKey() {
        let args = CloudSettings.arguments(provider: .anthropic, url: "https://ignored.example", model: nil, decisionModel: "claude-haiku-5-5",
                                           embeddingModel: nil, consent: "2026-12-02")
        #expect(args == ["--Ollo:Cloud:Provider=anthropic", "--Ollo:Cloud:Consent=2026-12-02", "--Ollo:Cloud:DecisionModel=claude-haiku-5-5"])
        #expect(!args.joined().contains("ApiKey"))
    }

    @Test func aCustomProvider_isItsOneAddress() {
        let args = CloudSettings.arguments(provider: .custom, url: "https://llm.example.com/v1", model: "llama-4", decisionModel: nil, embeddingModel: nil, consent: "2026-12-02")
        #expect(args.contains("--Ollo:Cloud:Url=https://llm.example.com/v1"))
        #expect(args.contains("--Ollo:Cloud:Model=llama-4"))
    }

    @Test func theHost_isThePresetsOrAnHttpsAddresssOnly() {
        #expect(CloudSettings.host(.anthropic, url: "https://evil.example") == "api.anthropic.com")
        #expect(CloudSettings.host(.openai, url: nil) == "api.openai.com")
        #expect(CloudSettings.host(.custom, url: "https://LLM.example.com/v1") == "llm.example.com")
        #expect(CloudSettings.host(.custom, url: "http://llm.example.com/v1") == nil)
        #expect(CloudSettings.host(.custom, url: "https://user:pw@llm.example.com/v1") == nil)
        #expect(CloudSettings.host(.custom, url: "https://llm.example.com/v1?key=x") == nil)
        #expect(CloudSettings.host(.custom, url: nil) == nil)
    }

    @Test func thePresets_haveACheaperModelForTheFrequentChecks() {
        #expect(CloudProvider.anthropic.model == "claude-opus-5-5")
        #expect(CloudProvider.anthropic.decisionModel == "claude-haiku-5-5")
        #expect(CloudProvider.anthropic.embeddingModel == nil)
        #expect(CloudProvider.openai.decisionModel == "gpt-6-luna")
        #expect(CloudProvider.openai.embeddingModel == "text-embedding-3-small")
    }

    @Test func theWarning_saysWhatIsSent_whoseTermsApply_andWhoToTell() {
        let text = CloudSettings.warning(host: "api.anthropic.com")
        for part in ["full transcript", "notes", "memory", "live transcript", "Ask questions", "so far", "Catch me up", "titles and gists", "embedding model", "speakers", "tags", "Keep-local project's meetings, name and tags are never sent", "audio is never sent", "terms", "train", "people on your calls", "Keep local"] {
            #expect(text.contains(part), "the warning names: \(part)")
        }
    }

    @Test func withoutEmbeddings_searchSaysWhatItUses() {
        #expect(CloudSettings.searchNote(.anthropic, localEmbedding: nil).contains("no embedding model"))
        #expect(CloudSettings.searchNote(.anthropic, localEmbedding: "nomic").contains("nomic"))
        #expect(CloudSettings.searchNote(.openai, localEmbedding: nil).contains("Keep-local ones are found by their words"))
    }

    @Test func theKey_goesOnStdin_withTheOthers_onlyWhenThereIsOne() {
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: nil) == "Sync=s\nUser=u\n\n")
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: "sk-1") == "Sync=s\nUser=u\nCloud=sk-1\n\n")
    }

    @Test func theDay_isWrittenTheSameEverywhere() {
        #expect(CloudSettings.today(Date(timeIntervalSince1970: 1_796_212_800)) == "2026-12-02")
    }

    @Test func aKeyCommand_mayPrintAProvidersKey_notOnlyOllosOwn() {
        #expect(CloudSettings.looksLikeKey("sk-ant-api03-" + String(repeating: "a", count: 40)))
        #expect(CloudSettings.looksLikeKey("sk-proj-AbC_123-xyz.456789012"))
        #expect(!CloudSettings.looksLikeKey("short"))
        #expect(!CloudSettings.looksLikeKey("has a space in it but is long enough"))
        #expect(!CloudSettings.looksLikeKey(""))
    }

    @Test func aCommandThatPrintsAnAnthropicKey_isAccepted() async throws {
        let key = "sk-ant-api03-" + String(repeating: "b", count: 40)
        let read = try await KeyCommand.run("echo \(key)", accepts: CloudSettings.looksLikeKey, expected: "an API key")
        #expect(read == key)
    }
}
