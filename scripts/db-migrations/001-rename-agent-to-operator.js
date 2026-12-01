// mongosh script: renames the human reviewer from "Agent" to "Operator" in stored enum values.
//   messages.authorType:   "Agent"        -> "Operator"
//   conversations.status:  "WaitingAgent" -> "WaitingOperator"
//
// Temporary, for development databases created before the rename. Safe to run more than once.
// Usage: see README.md next to this file. The database defaults to "supporthub"; set SUPPORTHUB_DB to change it.

const databaseName = process.env.SUPPORTHUB_DB || "supporthub";
const target = db.getSiblingDB(databaseName);

if (!target.getCollectionNames().includes("conversations")) {
  print(`Database "${databaseName}" has no conversations collection; nothing to migrate. Check SUPPORTHUB_DB.`);
  quit(1);
}

const messages = target.messages.updateMany({ authorType: "Agent" }, { $set: { authorType: "Operator" } });
const conversations = target.conversations.updateMany({ status: "WaitingAgent" }, { $set: { status: "WaitingOperator" } });

print(`Database "${databaseName}":`);
print(`  messages:      ${messages.modifiedCount} of ${messages.matchedCount} matched updated (authorType Agent -> Operator)`);
print(`  conversations: ${conversations.modifiedCount} of ${conversations.matchedCount} matched updated (status WaitingAgent -> WaitingOperator)`);
