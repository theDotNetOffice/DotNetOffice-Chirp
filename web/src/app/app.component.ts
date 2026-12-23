import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ApiService, StepInfo } from './api.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
  <div class="stepbar">
    <span class="steptag">STEP {{ step()?.step ?? '?' }}</span>
    <b>{{ step()?.name ?? 'connecting…' }}</b>
    <span class="muted">cache: {{ step()?.cache ?? '-' }}</span>
    <span class="grow"></span>
    <span class="muted">logged in as <b>user {{ api.userId() }}</b></span>
    <button class="ghost" (click)="switchUser()">switch user</button>
  </div>
  <div class="layout">
    <nav class="side">
      <div class="logo"><svg width="34" height="34" viewBox="0 0 64 64"><path d="M14 18h36a6 6 0 0 1 6 6v14a6 6 0 0 1-6 6H30l-10 8v-8h-6a6 6 0 0 1-6-6V24a6 6 0 0 1 6-6z" fill="#22d3ee"/><circle cx="24" cy="31" r="3" fill="#0b1220"/><circle cx="32" cy="31" r="3" fill="#0b1220"/><circle cx="40" cy="31" r="3" fill="#0b1220"/></svg>
        <span>DotNetOffice <em>Chirp</em></span></div>
      <a routerLink="/" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }">🏠 Home</a>
      <a [routerLink]="['/profile', api.userId()]" routerLinkActive="on">👤 Profile</a>
      <a routerLink="/dashboard" routerLinkActive="on">📊 Cache Dashboard</a>
      <div class="traces">
        <div class="muted small">LAST REQUESTS</div>
        @for (t of api.lastTraces(); track $index) {
          <div class="trace">
            <span class="badge" [class]="t.cache">{{ t.cache }}</span>
            <span class="call">{{ t.call }}</span>
            <span class="ms" [class.slow]="t.totalMs > 300">{{ t.status === 0 ? 'ERR' : t.status }} · {{ t.totalMs }} ms · {{ t.server }}</span>
          </div>
        }
      </div>
    </nav>
    <main><router-outlet /></main>
  </div>
  <footer>© 2026 The DotNet Office · DotNetOffice Chirp is a demo app for learning caching</footer>
  `
})
export class AppComponent implements OnInit {
  api = inject(ApiService);
  step = signal<StepInfo | null>(null);

  ngOnInit() { this.api.step().subscribe(r => this.step.set(r.data)); }

  switchUser() {
    this.api.randomUser().subscribe(r => { if (r.data) { this.api.setUser(r.data.id); location.reload(); } });
  }
}
