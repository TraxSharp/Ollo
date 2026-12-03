Feature: The cloud model
  Ollo is local by default. When Ada turns a cloud model on, the page says so plainly on every view, a summary says
  which model wrote it and where, and a project she keeps local never reaches the cloud. The warning itself comes before
  anything is sent, where the cloud model is turned on (the Mac app's Settings, or ops/docker/local.sh --cloud): the
  page shows the day it was agreed to, and never the key.

  Scenario: Without a cloud model nothing on the page mentions one
    Given Ada uses Ollo in a browser
    And Ollo has checked its models
    When Ada opens Ollo
    Then the sidebar doesn't mention the cloud

  @cloud
  Scenario: The sidebar says plainly that summaries go to the cloud
    Given Ada uses Ollo in a browser
    And Ollo has checked its models
    When Ada opens Ollo
    Then the sidebar says "Summaries: Claude", marked cloud
    And the sidebar says "Summaries (Keep local)"

  @cloud
  Scenario: A summary written in the cloud says so
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    Then the summary says it was written in the cloud

  @cloud
  Scenario: Ada keeps a project local from its menu
    Given Ada uses Ollo in a browser
    And Ada has a project "Legal"
    When Ada opens Ollo
    And Ada turns on Keep local for "Legal"
    Then "Legal" is marked local

  @cloud
  Scenario: A meeting of a project kept local is summarized by the local model only
    Given Ada uses Ollo in a browser
    And Ada has a project "Legal" kept local
    And Ada has a meeting "Contract review" in "Legal"
    When Ada opens the meeting "Contract review"
    Then the summary says it was written locally
    And "Legal" is marked local
    And the cloud model was never sent "Contract review"

  @cloud
  Scenario: Settings shows the agreement to the warning, and never the key
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    And Ada opens Settings
    And Ada opens every setting Ollo runs with
    Then the setting "Cloud:Provider" is "anthropic"
    And the setting "Cloud:Consent" is "2026-12-02"
    And the setting "Cloud:ApiKey" is "set"
    And the page never shows the cloud model's key
