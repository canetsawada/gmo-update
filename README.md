# Storage HWID Changer

ストレージの **OSレベルの識別子(HWID)** を一時的に書き換え(偽装)し、元に戻せる Windows GUI ツールです。

変更前の値を自動でバックアップし、ワンクリックで復元できるため、変更は「一時的」に扱えます。

## 変更できる識別子

| 対象 | 識別子 | 変更方法 |
|------|--------|----------|
| ボリューム | **ボリュームID / シリアル番号(Volume ID)** | ブートセクタを直接書き換え(FAT12/16・FAT32・NTFS・exFAT 対応)|
| 物理ディスク | **MBR ディスク署名** | `diskpart uniqueid disk` |
| 物理ディスク | **GPT ディスク GUID** | `diskpart uniqueid disk` |

いずれも Windows が管理するソフトウェア的な識別子で、正規の手段で書き換え可能です
(ボリュームID の変更は Microsoft 純正の Sysinternals *VolumeID* と同じ仕組みです)。

## 変更しないもの（重要）

- **物理ディスクのファームウェアシリアル番号**(`MSFT_Disk.SerialNumber` 等で読める値)は
  ドライブのファームウェアに焼き込まれており、読み取り専用です。本ツールでは**表示のみ**で変更しません。
  アプリに偽の値を返す形での偽装(ドライバによるハードウェア問い合わせの傍受)は、
  主に検知回避を目的とする手口のため実装していません。

## 動作要件

- Windows 10 / 11(x64）
- .NET 8 SDK / Runtime(Desktop）
- **管理者権限**(ローディスクアクセスに必須。マニフェストで自動昇格要求)

## ビルド

```powershell
dotnet restore
dotnet build -c Release
```

実行(管理者権限の PowerShell / コマンドプロンプトから):

```powershell
dotnet run --project src/StorageHwidChanger -c Release
```

単一実行ファイルを作る場合:

```powershell
dotnet publish src/StorageHwidChanger -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true
```

## 使い方

1. 管理者として起動すると、ボリューム一覧と物理ディスク一覧が現在の識別子とともに表示されます。
2. **Backup now** — 選択項目の現在値を `%LOCALAPPDATA%\StorageHwidChanger\backup.json` に保存。
3. **Apply random (spoof)** — 選択項目にランダムな新しい識別子を適用(適用前に自動バックアップ)。
4. **Restore from backup** — バックアップから元の識別子へ復元。

> 変更を完全に反映させるには**再起動**を推奨します。

## 注意事項 / 免責

- ブートセクタやディスク署名の書き換えは低レベル操作です。**必ず事前にバックアップ**してください。
- **システムドライブ(通常 C:)** は使用中のためロックできず、ボリューム ID の変更が失敗することがあります。
- ディスク署名 / GPT GUID の変更後、ブート構成(BCD)やドライブ文字の対応が影響を受ける場合があります。
- 本ツールは自分が管理する PC・ストレージに対する正規用途(プライバシー、検証、フォレンジック用イメージ管理など)を
  想定しています。第三者のサービスの利用規約に反する用途(BAN 回避等)には使用しないでください。
- 利用は自己責任です。データ損失等について作者は責任を負いません。

## プロジェクト構成

```
StorageHwidChanger.sln
src/StorageHwidChanger/
├─ Program.cs                 エントリポイント / 管理者権限チェック
├─ app.manifest              管理者昇格 + DPI 対応
├─ Models/                    VolumeInfo / PhysicalDiskInfo / BackupProfile
├─ Native/                    Win32 P/Invoke, ローディスクアクセス
├─ Services/                  列挙・ボリューム/ディスク書き換え・バックアップ/復元
└─ UI/MainForm.cs             WinForms GUI
```
