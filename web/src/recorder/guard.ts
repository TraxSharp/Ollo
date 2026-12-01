/**
 * Runs `build` on something already open (a microphone, an audio graph); if it throws, closes that first and then
 * throws on, so a failed start never leaves the microphone or the Mac's sound running.
 */
export async function closingOnThrow<T>(close: () => Promise<void> | void, build: () => Promise<T> | T): Promise<T> {
  try {
    return await build();
  } catch (e) {
    try {
      await close();
    } catch {
      // The first failure is the one worth reporting.
    }
    throw e;
  }
}
