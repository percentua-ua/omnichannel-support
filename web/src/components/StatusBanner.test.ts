import { describe, expect, it } from "vitest";
import { systemStatus } from "@/test/fakeApi";
import { configurationWarnings } from "./StatusBanner";

describe("status banner", () => {
  it("UI-002 warns when AI, embeddings, channels or knowledge sources are missing", () => {
    expect(configurationWarnings(systemStatus())).toEqual([]);

    const warnings = configurationWarnings(
      systemStatus({ ai: { enabled: false, model: "", fastModel: "" }, embeddings: { enabled: false, model: "" }, channels: [], knowledgeSources: [] }),
    );

    expect(warnings).toHaveLength(4);
  });
});
