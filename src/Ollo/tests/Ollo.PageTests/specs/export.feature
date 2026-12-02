Feature: Exporting a meeting
  Export saves a meeting as a file in Downloads: Markdown and Word with the summary, the type's sections and the
  transcript; the transcript as text and as subtitles, with the speakers' names and the word corrections applied; and a
  PDF through the print dialog, with the meeting alone on the page.

  Background:
    Given Ada has a meeting "Team standup" summarized as a Standup
    And Ada has named "Speaker 1" "Grace" in "Team standup"
    And Ada has a word correction from "words" to "phrases"

  Scenario: Markdown has the summary, the sections and the transcript
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "Markdown (.md)"
    Then Ada gets the file "Team standup.md"
    And the file has "## Team standup"
    And the file has "They talked."
    And the file has "### Blockers"
    And the file has "- Blockers from the meeting"
    And the file has "- [ ] **You**: Send the notes"
    And the file has "### Transcript"
    And the file has "**Grace** [0:00]: phrases in 00000.wav"
    And the file does not have "words in"

  Scenario: Word has the same, as well-formed XML
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "Word (.docx)"
    Then Ada gets the file "Team standup.docx"
    And every part of the Word file is well-formed XML
    And the Word document has "Team standup"
    And the Word document has "They talked."
    And the Word document has "Blockers from the meeting"
    And the Word document has "Transcript"
    And the Word document has "phrases in 00000.wav"

  Scenario: The transcript as text names the speakers and applies the corrections
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "Transcript (.txt)"
    Then Ada gets the file "Team standup.txt"
    And the file starts with "Team standup"
    And the file has a line "Grace [0:00]"
    And the file has "phrases in 00000.wav"
    And the file does not have "words in"

  Scenario: SubRip subtitles are timed from the transcript
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "Subtitles (.srt)"
    Then Ada gets the file "Team standup.srt"
    And the file starts with "1"
    And every cue is timed as "00:00:00,000 --> 00:00:00,000"
    And the file has "Grace: phrases in 00000.wav"

  Scenario: WebVTT subtitles are timed from the transcript
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "Subtitles (.vtt)"
    Then Ada gets the file "Team standup.vtt"
    And the file starts with "WEBVTT"
    And every cue is timed as "00:00:00.000 --> 00:00:00.000"
    And the file has "<v Grace>phrases in 00000.wav"

  Scenario: A PDF prints the meeting alone
    Given Ada uses Ollo in a browser
    When Ada opens the meeting "Team standup"
    And Ada exports it as "PDF (print)…"
    Then the browser's print dialog opens
    And the page says "For a PDF, choose Save as PDF in the print dialog"
    When the page is printed
    Then the printed page shows the heading "Team standup"
    And the printed page shows the summary
    And the printed page hides the meeting's buttons
    And the printed page hides the sidebar
    And the page prints as a PDF

  Scenario: The transcript's files wait for the transcript
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Late upload" that is still uploading
    When Ada opens the meeting "Late upload"
    And Ada opens the Export menu
    Then "Markdown (.md)" can be chosen
    And "Word (.docx)" can be chosen
    But "Transcript (.txt)" can't be chosen yet
    And "Subtitles (.srt)" can't be chosen yet
    And "Subtitles (.vtt)" can't be chosen yet

  Scenario: A title with markup stays text in Word
    Given Ada uses Ollo in a browser
    And Ada has a meeting "<b>Q3</b> & co's plan"
    When Ada opens the meeting "<b>Q3</b> & co's plan"
    And Ada exports it as "Word (.docx)"
    Then Ada gets the file "b Q3 b & co's plan.docx"
    And every part of the Word file is well-formed XML
    And the Word document has "<b>Q3</b> & co's plan"

  Scenario: In the Mac app, the app prints the PDF
    Given Ada uses Ollo in the Mac app
    When Ada opens the meeting "Team standup"
    And Ada exports it as "PDF (print)…"
    Then the Mac app is asked to print "Team standup"
    And the browser's print dialog doesn't open
