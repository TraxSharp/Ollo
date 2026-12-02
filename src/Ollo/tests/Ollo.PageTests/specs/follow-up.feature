Feature: Drafting a follow-up email
  Draft email writes a follow-up from the summary, for Ada to read over and send herself: in a browser it opens her mail
  app, and in the Mac app the share menu. It never includes the transcript.

  Scenario: In a browser the draft opens in the mail app
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    And Ada drafts a follow-up email
    Then the browser is asked to open an email with the subject "Notes: Pricing review"
    And the email's body has "Here are my notes from Pricing review."
    And the email's body has "- You: Send the notes"
    And the email's body does not have "words in"
    And the page says "Opened in your mail app: read it over before sending"

  Scenario: Notes too long for a mail link go on the clipboard
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Planning day" with long notes
    When Ada opens the meeting "Planning day"
    And Ada drafts a follow-up email
    Then the browser is asked to open an email with the subject "Notes: Planning day"
    And the email has no body
    And the clipboard's plain text has "Here are my notes from Planning day."
    And the page says "The notes are too long for a mail link: the body is on the clipboard, paste it into the email"

  Scenario: In the Mac app the draft goes to the share menu
    Given Ada uses Ollo in the Mac app
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    And Ada drafts a follow-up email
    Then the Mac app is asked to share "Notes: Pricing review"
    And the shared text has "Here are my notes from Pricing review."
    And the shared text has "- You: Send the notes"
    And the shared text does not have "words in"
    And the page says "Pick where to send it, then read it over before sending"
    And the browser is not asked to open a link
