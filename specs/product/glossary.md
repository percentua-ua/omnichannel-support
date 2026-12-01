# Glossary

| Term | Meaning |
| --- | --- |
| Channel | A messenger integration (Telegram, Simulator, …) |
| Contact | A customer identity within one channel |
| Conversation | All messages with one customer in one chat of one channel |
| Operator | Support employee who reviews drafts and replies in the admin UI (formerly called "agent"; author type `Operator`) |
| Draft | AI-proposed reply waiting for an operator decision |
| Needs human | Draft flag: the operator must handle it personally (see assistant rules) |
| Knowledge source | Where the truth lives: Markdown folder or Confluence space |
| Chunk | Indexed piece of a knowledge document with its embedding |
| Job | Durable background task in the `jobs` collection |
| Lock | Named lock with an expiry in the `locks` collection (formerly called lease); jobs and drafts use the same idea through their `lockedUntil` fields |
