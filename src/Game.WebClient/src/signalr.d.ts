// Minimal ambient declarations for the browser SignalR bundle loaded in index.html.
// Allows strict TypeScript compilation via Microsoft.TypeScript.MSBuild without requiring npm install.
declare namespace signalR {
    enum LogLevel {
        Trace = 0,
        Debug = 1,
        Information = 2,
        Warning = 3,
        Error = 4,
        Critical = 5,
        None = 6
    }

    interface HubConnection {
        readonly state: string;
        start(): Promise<void>;
        stop(): Promise<void>;
        on<T>(methodName: string, newMethod: (payload: T) => void): void;
        onreconnecting(callback: (error?: Error) => void): void;
        onreconnected(callback: (connectionId?: string) => void): void;
        onclose(callback: (error?: Error) => void): void;
        invoke<TResult = void>(methodName: string, ...args: unknown[]): Promise<TResult>;
    }

    class HubConnectionBuilder {
        withUrl(url: string): HubConnectionBuilder;
        withAutomaticReconnect(retryDelays?: number[]): HubConnectionBuilder;
        configureLogging(logLevel: LogLevel): HubConnectionBuilder;
        build(): HubConnection;
    }
}
