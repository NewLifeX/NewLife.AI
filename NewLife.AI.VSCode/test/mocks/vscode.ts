/* eslint-disable @typescript-eslint/no-explicit-any */
/**
 * 测试用 vscode 运行时替身。只实现扩展实际用到的 API，
 * 让扩展代码在 Node 中完成一次真实的激活与模型注册。
 */

export const version = '1.149.0';

export class EventEmitter<T> {
  private readonly listeners: Array<(value: T) => void> = [];

  readonly event = (listener: (value: T) => void): { dispose(): void } => {
    this.listeners.push(listener);
    return { dispose: () => this.listeners.splice(this.listeners.indexOf(listener), 1) };
  };

  fire(value: T): void {
    for (const listener of this.listeners) listener(value);
  }

  dispose(): void {
    this.listeners.length = 0;
  }
}

export const StatusBarAlignment = { Left: 1, Right: 2 };
export const ViewColumn = { Active: -1, Beside: -2, One: 1 };

export class ThemeColor {
  constructor(readonly id: string) {}
}

export class ThemeIcon {
  constructor(readonly id: string) {}
}

export class Uri {
  private constructor(readonly raw: string) {}

  get fsPath(): string {
    return this.raw;
  }

  toString(): string {
    return this.raw;
  }

  static parse(value: string): Uri {
    return new Uri(value);
  }

  static file(fsPath: string): Uri {
    return new Uri(fsPath);
  }

  static joinPath(base: Uri, ...parts: string[]): Uri {
    const separator = base.fsPath.includes('\\') ? '\\' : '/';
    return new Uri([base.fsPath, ...parts].join(separator));
  }
}

export const env = {
  language: 'zh-cn',
  appName: 'Visual Studio Code',
  async openExternal(uri: Uri): Promise<boolean> {
    mockState.openedExternally.push(uri.toString());
    return true;
  },
};

export interface MockStatusBarItem {
  text: string;
  tooltip?: string;
  command?: unknown;
  name?: string;
  backgroundColor?: unknown;
  color?: unknown;
  show(): void;
  hide(): void;
  dispose(): void;
}

export interface MockCommandRegistration {
  id: string;
  handler: (...args: any[]) => any;
}

export interface MockModelProvider {
  vendor: string;
  instance: any;
}

export const mockState = {
  commands: [] as MockCommandRegistration[],
  modelProviders: [] as MockModelProvider[],
  statusBarItems: [] as MockStatusBarItem[],
  messages: [] as Array<{ kind: string; message: string }>,
  output: [] as string[],
  configurations: {} as Record<string, unknown>,
  secretValues: new Map<string, string>(),
  chatParticipants: [] as Array<{ id: string; handler: any }>,
  createChatParticipantAvailable: true,
  languageModelSelections: [] as Record<string, unknown>[],
  webviewPanels: [] as any[],
  openedExternally: [] as string[],
  executedCommands: [] as Array<{ command: string; args: any[] }>,
  reset(): void {
    this.commands = [];
    this.modelProviders = [];
    this.statusBarItems = [];
    this.messages = [];
    this.output = [];
    this.configurations = {};
    this.secretValues = new Map();
    this.chatParticipants = [];
    this.createChatParticipantAvailable = true;
    this.languageModelSelections = [];
    this.webviewPanels = [];
    this.openedExternally = [];
    this.executedCommands = [];
  },
};

export const window = {
  createOutputChannel(name: string) {
    return {
      name,
      appendLine(line: string) {
        mockState.output.push(line);
      },
      show() {
        // no-op
      },
      dispose() {
        // no-op
      },
    };
  },
  createStatusBarItem(_alignment?: number, _priority?: number) {
    const item: MockStatusBarItem = {
      text: '',
      show() {
        // no-op
      },
      hide() {
        // no-op
      },
      dispose() {
        // no-op
      },
    };
    mockState.statusBarItems.push(item);
    return item;
  },
  showInformationMessage(message: string, ..._args: any[]) {
    mockState.messages.push({ kind: 'info', message });
    return Promise.resolve(undefined);
  },
  showWarningMessage(message: string, ..._args: any[]) {
    mockState.messages.push({ kind: 'warning', message });
    return Promise.resolve(undefined);
  },
  showErrorMessage(message: string, ..._args: any[]) {
    mockState.messages.push({ kind: 'error', message });
    return Promise.resolve(undefined);
  },
  async showQuickPick(items: any[]) {
    return items[0];
  },
  async showInputBox() {
    return undefined;
  },
  async showSaveDialog() {
    return undefined;
  },
  createWebviewPanel(_viewType: string, title: string) {
    const panel = {
      title,
      visible: true,
      webview: {
        html: '',
        cspSource: 'vscode-resource:',
        onDidReceiveMessage() {
          return { dispose() {} };
        },
        postMessage: async () => true,
      },
      onDidDispose() {
        return { dispose() {} };
      },
      onDidChangeViewState() {
        return { dispose() {} };
      },
      reveal() {
        // no-op
      },
      dispose() {
        // no-op
      },
    };
    mockState.webviewPanels.push(panel);
    return panel;
  },
};

export const workspace = {
  getConfiguration() {
    return {
      get<T>(key: string, defaultValue?: T): T | undefined {
        return (mockState.configurations[key] as T | undefined) ?? defaultValue;
      },
      update: async () => undefined,
    };
  },
  onDidChangeConfiguration() {
    return { dispose() {} };
  },
};

export const commands = {
  registerCommand(id: string, handler: (...args: any[]) => any) {
    mockState.commands.push({ id, handler });
    return { dispose() {} };
  },
  executeCommand: async (command: string, ...args: any[]) => {
    mockState.executedCommands.push({ command, args });
    return undefined;
  },
};

export const lm = {
  async selectChatModels(selector: Record<string, unknown>) {
    mockState.languageModelSelections.push(selector);
    const vendor = typeof selector.vendor === 'string' ? selector.vendor : '';
    const provider = mockState.modelProviders.find((item) => item.vendor === vendor);
    if (!provider) return [];
    return provider.instance.provideLanguageModelChatInformation({ silent: true }, {
      isCancellationRequested: false,
    });
  },
  registerLanguageModelChatProvider(vendor: string, instance: any) {
    mockState.modelProviders.push({ vendor, instance });
    return { dispose() {} };
  },
  onDidChangeChatModels() {
    return { dispose() {} };
  },
};

export const chat = {
  createChatParticipant(id: string, handler: any) {
    if (!mockState.createChatParticipantAvailable) throw new Error('not supported');
    mockState.chatParticipants.push({ id, handler });
    return {
      id,
      handler,
      iconPath: undefined,
      onDidReceiveFeedback: () => ({ dispose() {} }),
      dispose() {},
    };
  },
};

export enum LanguageModelChatMessageRole {
  User = 1,
  Assistant = 2,
}

export enum LanguageModelChatToolMode {
  Auto = 1,
  Required = 2,
}

export class LanguageModelTextPart {
  constructor(public value: string) {}
}

export class LanguageModelToolCallPart {
  constructor(
    public callId: string,
    public name: string,
    public input: object
  ) {}
}

export class LanguageModelDataPart {
  constructor(
    public data: Uint8Array,
    public mimeType: string
  ) {}

  static text(value: string, mime = 'text/plain') {
    return new LanguageModelDataPart(new Uint8Array(Buffer.from(value, 'utf8')), mime);
  }

  static json(value: unknown) {
    return new LanguageModelDataPart(new Uint8Array(Buffer.from(JSON.stringify(value), 'utf8')), 'application/json');
  }
}

export class LanguageModelError extends Error {
  code = 'Unknown';

  static NoPermissions(message?: string) {
    const error = new LanguageModelError(message);
    error.code = 'NoPermissions';
    return error;
  }

  static Blocked(message?: string) {
    const error = new LanguageModelError(message);
    error.code = 'Blocked';
    return error;
  }

  static NotFound(message?: string) {
    const error = new LanguageModelError(message);
    error.code = 'NotFound';
    return error;
  }
}

export enum ExtensionMode {
  Production = 1,
  Development = 2,
  Test = 3,
}

export interface ExtensionContext {
  extensionMode: ExtensionMode;
  subscriptions: Array<{ dispose(): void }>;
  globalState: {
    get<T>(key: string): T | undefined;
    update(key: string, value: unknown): Promise<void>;
  };
  globalStorageUri: Uri;
  secrets: {
    get(key: string): Promise<string | undefined>;
    store(key: string, value: string): Promise<void>;
    delete(key: string): Promise<void>;
    onDidChange(listener: (event: { key: string }) => void): { dispose(): void };
  };
}

/** 构造一个最小可用的扩展上下文 */
export function createExtensionContext(storageRoot: string, extensionMode: ExtensionMode = ExtensionMode.Production): ExtensionContext {
  const state = new Map<string, unknown>();
  return {
    extensionMode,
    subscriptions: [],
    globalState: {
      get: <T>(key: string) => state.get(key) as T | undefined,
      update: async (key: string, value: unknown) => {
        state.set(key, value);
      },
    },
    globalStorageUri: Uri.file(storageRoot),
    secrets: {
      get: async (key: string) => mockState.secretValues.get(key),
      store: async (key: string, value: string) => {
        mockState.secretValues.set(key, value);
      },
      delete: async (key: string) => {
        mockState.secretValues.delete(key);
      },
      onDidChange: () => ({ dispose() {} }),
    },
  };
}
