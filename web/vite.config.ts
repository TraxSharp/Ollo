import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// Built in the VM into the host's wwwroot, and served by the host on the same origin as /trax/graphql.
export default defineConfig({
  plugins: [react()],
  build: { outDir: "../src/Ollo/wwwroot", emptyOutDir: true },
});
