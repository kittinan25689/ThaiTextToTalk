# Proposed optional dialogue IPC v1

Stock Echoglossian is not known to publish this event. Keep the experimental IPC checkbox OFF unless a compatible publisher has been installed.

The subscriber listens to `ThaiTextToTalk.Dialogue.v1` using `GetIpcSubscriber<string, object>`. A future publisher can broadcast JSON via `GetIpcProvider<string, object>(...).SendMessage(json)`. This is a proposed contract, not an existing Echoglossian API.

Dialogue: `{"kind":"dialogue","lineId":"unique-per-visible-line","language":"th","text":"ยินดีต้อนรับ"}`

Clear: `{"kind":"clear","lineId":"unique-per-visible-line"}`

Publish only after the translation for the visible line is committed (cache or fresh), clear on hide/advance, never publish stale results, use globally unique line IDs. The consumer filters Thai, deduplicates, and cancels on clear or a new line. No upstream source was modified; request cooperation from the Echoglossian maintainer before distributing integration changes. IPC and database mode are mutually exclusive to avoid duplicate speech.
