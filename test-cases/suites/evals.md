# Assistant evals suite

Run when the draft prompt, the Claude model, the embedding model or the knowledge base changes.
All `TC-AST-001` … `TC-AST-016` cases from `../assistant-rules.md`, in order:

```powershell
./samples/perfume-shop/simulate.ps1
```

Record per case: pass / fail, and for failures the draft text and what was wrong. A failure is fixed by
changing the prompt, the knowledge base or the spec — never by editing the expected result to match.
