export type EditorSourceState = 'unloaded' | 'loading' | 'ready' | 'error';

/** A successful load authorizes writes only for that source generation. */
export class EditorSourceGuard {
  private epoch = 0;
  private phase: EditorSourceState = 'unloaded';

  get state(): EditorSourceState { return this.phase; }

  beginLoad(): number {
    this.phase = 'loading';
    return ++this.epoch;
  }

  commitLoad(epoch: number, apply: () => void): boolean {
    if (epoch !== this.epoch || this.phase !== 'loading') return false;
    apply();
    this.phase = 'ready';
    return true;
  }

  failLoad(epoch: number): boolean {
    if (epoch !== this.epoch || this.phase !== 'loading') return false;
    this.phase = 'error';
    return true;
  }

  invalidate(): void {
    ++this.epoch;
    this.phase = 'unloaded';
  }

  get saveEpoch(): number | null { return this.phase === 'ready' ? this.epoch : null; }
  canSave(epoch: number): boolean { return this.phase === 'ready' && epoch === this.epoch; }
}
