// mongosh script: renames the draft status "Superseded" to "Obsolete".
//   drafts.status:  "Superseded" -> "Obsolete"
//
// Temporary, for development databases created before the rename. Safe to run more than once.
// Usage: see README.md next to this file. The database defaults to "supporthub"; set SUPPORTHUB_DB to change it.

const databaseName = process.env.SUPPORTHUB_DB || "supporthub";
const target = db.getSiblingDB(databaseName);

if (!target.getCollectionNames().includes("drafts")) {
  print(`Database "${databaseName}" has no drafts collection; nothing to migrate. Check SUPPORTHUB_DB.`);
  quit(1);
}

const drafts = target.drafts.updateMany({ status: "Superseded" }, { $set: { status: "Obsolete" } });

print(`Database "${databaseName}":`);
print(`  drafts: ${drafts.modifiedCount} of ${drafts.matchedCount} matched updated (status Superseded -> Obsolete)`);
