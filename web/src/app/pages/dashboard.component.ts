import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { Subscription, forkJoin, interval, startWith, switchMap } from 'rxjs';
import { ApiService } from '../api.service';

interface Agg {
  step: number; stepName: string; instancesUp: string[];
  rps: number; dbQps: number; hits: number; misses: number; errors: number; rejected: number;
  hitRatio: number; p50: number; p95: number; p99: number; redisMb: number | null; rebuildsTotal: number;
  likesPerSec: number; likesTotal: number; pendingLikes: number | null; lru: { size: number; capacity: number; hits: number; evictions: number } | null;
  series: { rps: number[]; db: number[]; hitRatio: number[]; errors: number[]; rejected: number[]; rebuilds: number[]; likes: number[] };
}

@Component({
  selector: 'app-dashboard',
  imports: [DecimalPipe],
  template: `
  <div class="toolbar"><h2>📊 Cache Dashboard</h2><span class="grow"></span>
    <button class="ghost" (click)="warm()">🔥 Warm cache</button>
    <button class="ghost" (click)="flush()">🧹 Flush Redis</button>
  </div>
  @if (a(); as m) {
    <div class="muted small">STEP {{ m.step }} · {{ m.stepName }} · servers up: {{ m.instancesUp.join(', ') || 'none' }} · updated every second, last 120 s</div>
    <div class="tiles">
      <div class="tile"><div class="k">Requests / s</div><div class="v">{{ m.rps | number }}</div></div>
      <div class="tile"><div class="k">DB queries / s</div><div class="v" [class.bad]="m.dbQps > 300">{{ m.dbQps | number }}</div></div>
      <div class="tile"><div class="k">Cache hit ratio</div><div class="v" [class.good]="m.hitRatio >= 90">{{ m.hitRatio | number:'1.0-0' }}%</div></div>
      <div class="tile"><div class="k">p99 latency</div><div class="v" [class.bad]="m.p99 > 500">{{ m.p99 | number:'1.0-0' }} ms</div><div class="s">p50 {{ m.p50 | number:'1.0-0' }} · p95 {{ m.p95 | number:'1.0-0' }}</div></div>
      <div class="tile"><div class="k">Errors (5xx) / s</div><div class="v" [class.bad]="m.errors > 0">{{ m.errors | number }}</div></div>
      <div class="tile"><div class="k">Rejected (429) / s</div><div class="v">{{ m.rejected | number }}</div></div>
      <div class="tile"><div class="k">Trending rebuilds</div><div class="v">{{ m.rebuildsTotal | number }}</div><div class="s">total since start</div></div>
      <div class="tile"><div class="k">Redis memory</div><div class="v">{{ m.redisMb === null ? 'DOWN' : (m.redisMb | number:'1.0-1') + ' MB' }}</div></div>
    </div>
    @if (m.step >= 12) {
      <div class="tiles">
        <div class="tile"><div class="k">Likes / s</div><div class="v">{{ m.likesPerSec | number }}</div><div class="s">total {{ m.likesTotal | number }}</div></div>
        <div class="tile"><div class="k">Likes waiting in Redis</div><div class="v">{{ m.pendingLikes ?? '–' }}</div><div class="s">posts, flushed every 2 s</div></div>
        <div class="tile"><div class="k">Our LRU: hits</div><div class="v" [class.good]="(m.lru?.hits ?? 0) > 0">{{ m.lru?.hits ?? 0 | number }}</div><div class="s">{{ m.lru?.size ?? 0 }} / {{ m.lru?.capacity ?? 0 }} items</div></div>
        <div class="tile"><div class="k">Our LRU: evictions</div><div class="v">{{ m.lru?.evictions ?? 0 | number }}</div><div class="s">least recently used removed</div></div>
      </div>
    }
    <div class="charts">
      @for (c of charts; track c.key) {
        <div class="card chart">
          <div class="row"><b>{{ c.title }}</b><span class="grow"></span><span class="muted small">max {{ max(series(m, c.key)) | number:'1.0-0' }}</span></div>
          <svg viewBox="0 0 480 120" preserveAspectRatio="none">
            <polyline [attr.points]="points(series(m, c.key))" fill="none" [attr.stroke]="c.color" stroke-width="2.5" />
          </svg>
        </div>
      }
    </div>
  } @else { <div class="card muted">Waiting for the API servers…</div> }
  `
})
export class DashboardComponent implements OnInit, OnDestroy {
  api = inject(ApiService);
  a = signal<Agg | null>(null);
  sub?: Subscription;
  charts = [
    { key: 'rps', title: 'Requests / s', color: '#22d3ee' },
    { key: 'db', title: 'Database queries / s', color: '#f43f5e' },
    { key: 'hitRatio', title: 'Cache hit ratio %', color: '#34d399' },
    { key: 'errors', title: 'Errors (5xx) / s', color: '#fb923c' },
    { key: 'rejected', title: 'Rejected (429) / s', color: '#a78bfa' },
    { key: 'rebuilds', title: 'Trending rebuilds / s', color: '#fde047' }
  ] as const;

  ngOnInit() {
    this.sub = interval(1000).pipe(
      startWith(0),
      switchMap(() => forkJoin([this.api.metrics('m1'), this.api.metrics('m2')]))
    ).subscribe(ms => this.a.set(this.combine(ms.filter(m => m !== null))));
  }

  ngOnDestroy() { this.sub?.unsubscribe(); }

  combine(ms: any[]): Agg | null {
    if (!ms.length) return null;
    const sum = (k: string) => ms.reduce((s, m) => s + (m[k] ?? 0), 0);
    const sumSeries = (k: string): number[] => ms[0].series[k].map((_: number, i: number) => ms.reduce((s, m) => s + (m.series[k][i] ?? 0), 0));
    const hits = sumSeries('hits'), misses = sumSeries('misses');
    const ratio = hits.map((h, i) => (h + misses[i]) ? (100 * h) / (h + misses[i]) : 0);
    const h = sum('hits'), mi = sum('misses');
    return {
      step: ms[0].step, stepName: ms[0].stepName, instancesUp: ms.map(m => m.instance),
      rps: sum('rps'), dbQps: sum('dbQps'), hits: h, misses: mi, errors: sum('errors'), rejected: sum('rejected'),
      hitRatio: h + mi ? (100 * h) / (h + mi) : 0,
      p50: Math.max(...ms.map(m => m.p50)), p95: Math.max(...ms.map(m => m.p95)), p99: Math.max(...ms.map(m => m.p99)),
      redisMb: ms[0].redisUsedMb ?? null,
      rebuildsTotal: ms.reduce((s, m) => s + m.totals.trendingRebuilds, 0),
      likesPerSec: ms.reduce((s, m) => s + (m.series.likes?.at(-1) ?? 0), 0),
      likesTotal: ms.reduce((s, m) => s + (m.totals.likes ?? 0), 0),
      pendingLikes: ms[0].extra?.pendingLikes ?? null,
      lru: ms.some(m => m.extra?.lru) ? {
        size: ms.reduce((s, m) => s + (m.extra?.lru?.size ?? 0), 0), capacity: ms.reduce((s, m) => s + (m.extra?.lru?.capacity ?? 0), 0),
        hits: ms.reduce((s, m) => s + (m.extra?.lru?.hits ?? 0), 0), evictions: ms.reduce((s, m) => s + (m.extra?.lru?.evictions ?? 0), 0) } : null,
      series: { rps: sumSeries('rps'), db: sumSeries('db'), hitRatio: ratio, errors: sumSeries('errors'), rejected: sumSeries('rejected'), rebuilds: sumSeries('rebuilds'), likes: sumSeries('likes') }
    };
  }

  series(m: Agg, key: string): number[] { return (m.series as Record<string, number[]>)[key] ?? []; }
  max(v: number[]) { return v.length ? Math.max(...v) : 0; }
  points(v: number[]) {
    const mx = Math.max(1, ...v);
    return v.map((y, i) => `${(i * 480) / Math.max(1, v.length - 1)},${118 - (y / mx) * 110}`).join(' ');
  }

  warm() { this.api.warm().subscribe(); }
  flush() { this.api.flush().subscribe(); }
}
