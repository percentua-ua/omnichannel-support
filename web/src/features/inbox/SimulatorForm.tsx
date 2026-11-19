import { useState, type FormEvent } from "react";
import { useSimulateCustomer } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

/** UI-050: play the customer when the Simulator channel is enabled. */
export function SimulatorForm() {
  const [customerName, setCustomerName] = useState("Test customer");
  const [text, setText] = useState("");
  const simulate = useSimulateCustomer();

  function submit(e: FormEvent) {
    e.preventDefault();
    if (text.trim().length === 0) {
      return;
    }
    simulate.mutate({ customerName, text }, { onSuccess: () => setText("") });
  }

  return (
    <form onSubmit={submit} className="space-y-2 border-b bg-muted/40 px-3 py-3" aria-label="Simulate customer">
      <p className="text-xs font-medium text-muted-foreground">Simulate customer</p>
      <Input aria-label="Customer name" value={customerName} onChange={(e) => setCustomerName(e.target.value)} className="h-8 bg-background" />
      <div className="flex gap-2">
        <Input aria-label="Customer message" placeholder="Message" value={text} onChange={(e) => setText(e.target.value)} className="h-8 bg-background" />
        <Button type="submit" size="sm" disabled={simulate.isPending || text.trim().length === 0}>
          Send
        </Button>
      </div>
      {simulate.error && <p className="text-xs text-destructive">{simulate.error.message}</p>}
    </form>
  );
}
