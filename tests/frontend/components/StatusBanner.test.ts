import { describe, expect, it } from "vitest";
import { systemStatus } from "@tests/helpers/fakeApi";
import { configurationWarnings } from "@/components/StatusBanner";

describe("status banner", () => {
  it("UI-002 warns when AI, embeddings, channels or knowledge sources are missing", () => {
    expect(configurationWarnings(systemStatus())).toEqual([]);

    const warnings = configurationWarnings(
      systemStatus({ ai: { enabled: false, model: "", fastModel: "" }, embeddings: { enabled: false, model: "" }, channels: [], knowledgeSources: [] }),
    );

    expect(warnings).toHaveLength(4);
  });
});
