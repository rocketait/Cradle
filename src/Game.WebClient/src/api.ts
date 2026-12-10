import { AccountDto, PlayerCharacterDto } from "./models.js";

async function parseJsonOrThrow<T>(response: Response): Promise<T> {
    if (!response.ok) {
        let errorMessage = `Request failed (${response.status})`;
        try {
            const payload = (await response.json()) as { error?: string };
            if (payload?.error) {
                errorMessage = payload.error;
            }
        } catch {
            // Fall back to HTTP status text if body is not JSON.
        }
        throw new Error(errorMessage);
    }

    return (await response.json()) as T;
}

export async function getAccounts(): Promise<AccountDto[]> {
    const response = await fetch("/api/accounts");
    return parseJsonOrThrow<AccountDto[]>(response);
}

export async function createAccount(displayName: string): Promise<AccountDto> {
    const response = await fetch("/api/accounts", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ displayName })
    });
    return parseJsonOrThrow<AccountDto>(response);
}

export async function getCharacters(accountId: string): Promise<PlayerCharacterDto[]> {
    const response = await fetch(`/api/accounts/${encodeURIComponent(accountId)}/characters`);
    return parseJsonOrThrow<PlayerCharacterDto[]>(response);
}

export async function createCharacter(accountId: string, name: string): Promise<PlayerCharacterDto> {
    const response = await fetch("/api/characters", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ accountId, name })
    });
    return parseJsonOrThrow<PlayerCharacterDto>(response);
}

async function ensureOk(response: Response): Promise<void> {
    if (response.ok) {
        return;
    }

    let errorMessage = `Request failed (${response.status})`;
    try {
        const payload = (await response.json()) as { error?: string };
        if (payload?.error) {
            errorMessage = payload.error;
        }
    } catch {
        // Fall back to HTTP status text if body is not JSON.
    }
    throw new Error(errorMessage);
}

export async function deleteAccount(accountId: string): Promise<void> {
    const response = await fetch(`/api/accounts/${encodeURIComponent(accountId)}`, {
        method: "DELETE"
    });
    await ensureOk(response);
}

export async function deleteCharacter(characterId: string): Promise<void> {
    const response = await fetch(`/api/characters/${encodeURIComponent(characterId)}`, {
        method: "DELETE"
    });
    await ensureOk(response);
}
