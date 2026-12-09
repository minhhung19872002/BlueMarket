// iOS keeps keychain items after the app is deleted (or its data is cleared), unlike the app's own storage:
// a reinstalled app must not open the previous user's session (ATTT 2.1). The marker lives in the app's storage.
export interface InstallMarker {
  get: () => Promise<string | null>;
  set: () => Promise<void>;
}

/** Clears the saved session when this install has no marker yet; returns whether it did. */
export async function dropSessionLeftByPreviousInstall(marker: InstallMarker, clear: () => Promise<void>): Promise<boolean> {
  if (await marker.get()) return false;
  await clear();
  await marker.set();
  return true;
}
