import { readFileSync } from "node:fs";
import { fileURLToPath, URL } from "node:url";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

const api = "http://localhost:5080";
// UI tests live outside the app, in tests/frontend (mirroring src/).
const tests = fileURLToPath(new URL("../../tests/frontend", import.meta.url));
// Files in tests/frontend have no node_modules above them; resolve every package from this app instead.
const pkg = JSON.parse(readFileSync(new URL("./package.json", import.meta.url), "utf8")) as {
  dependencies?: Record<string, string>;
  devDependencies?: Record<string, string>;
};
const packages = Object.keys({ ...pkg.dependencies, ...pkg.devDependencies });

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      "@": fileURLToPath(new URL("./src", import.meta.url)),
      "@tests": tests,
    },
    dedupe: packages,
  },
  server: {
    port: 5173,
    proxy: {
      "/api": api,
      "/hubs": { target: api, ws: true },
      // Sign-in (AUTH-001): the Host header stays localhost:5173, so Google returns to http://localhost:5173/signin-google.
      "/auth": { target: api, changeOrigin: false },
      "/signin-google": { target: api, changeOrigin: false },
    },
    fs: { allow: [".", tests] },
  },
  build: {
    // Served by the API (API-012).
    outDir: "../backend/SupportHub.Api/wwwroot",
    emptyOutDir: true,
  },
  test: {
    environment: "jsdom",
    dir: tests,
    setupFiles: [`${tests}/helpers/setup.ts`],
    css: false,
  },
});
