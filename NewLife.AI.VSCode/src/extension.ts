import * as vscode from 'vscode';

export function activate(context: vscode.ExtensionContext): void {
  context.subscriptions.push(
    vscode.commands.registerCommand('newlife-ai-provider.showStatus', () => {
      void vscode.window.showInformationMessage(
        'NewLife AI Provider 骨架已激活；模型提供商、用量账本和界面尚未实现。'
      );
    })
  );
}

export function deactivate(): void {}
