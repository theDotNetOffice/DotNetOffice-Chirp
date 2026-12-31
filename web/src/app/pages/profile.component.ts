import { Component, OnInit, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ApiService, Profile, Trace } from '../api.service';

interface Read { n: number; bio: string; trace: Trace; }

@Component({
  selector: 'app-profile',
  imports: [FormsModule, DecimalPipe],
  template: `
  @if (profile(); as p) {
    <div class="card profile">
      <div class="avatar big">{{ p.user.name[0] }}</div>
      <div>
        <h2>{{ p.user.name }} @if (p.user.isCelebrity) { <span class="verified">✔</span> }</h2>
        <div class="muted">&#64;{{ p.user.handle }} · user {{ p.user.id }}</div>
        <p>{{ p.user.bio }}</p>
        <div class="small"><b>{{ p.user.followers | number }}</b> followers · <b>{{ p.following }}</b> following · <b>{{ p.postCount }}</b> posts</div>
      </div>
    </div>
  }

  <div class="card">
    <h3>✏ Update bio (cache invalidation demo)</h3>
    <div class="row"><input [(ngModel)]="bio" placeholder="New bio"><button (click)="save()" [disabled]="!bio.trim()">Save</button></div>
    <p class="muted small">Saving updates PostgreSQL first, then deletes the cache key. Then read the profile 10 times:
      every read is load-balanced between api1 and api2, so you can see if any server still shows the OLD bio.</p>
    <button class="ghost" (click)="readTen()">Read profile 10 times</button>
    <table class="reads">
      @for (r of reads(); track r.n) {
        <tr><td>#{{ r.n }}</td><td><span class="badge" [class]="r.trace.cache">{{ r.trace.cache }}</span></td><td>{{ r.trace.server }}</td>
          <td [class.stale]="r.bio !== latest()">{{ r.bio }}</td><td class="muted">{{ r.trace.totalMs }} ms</td></tr>
      }
    </table>
  </div>
  `
})
export class ProfileComponent implements OnInit {
  api = inject(ApiService);
  route = inject(ActivatedRoute);
  profile = signal<Profile | null>(null);
  reads = signal<Read[]>([]);
  latest = signal<string>('');
  bio = '';
  id = 0;

  ngOnInit() {
    this.route.paramMap.subscribe(pm => { this.id = Number(pm.get('id')); this.load(); });
  }

  load() { this.api.profile(this.id).subscribe(r => { this.profile.set(r.data); this.latest.set(r.data?.user.bio ?? ''); }); }

  save() {
    const b = this.bio.trim();
    this.api.updateBio(this.id, b).subscribe(() => { this.latest.set(b); this.bio = ''; this.reads.set([]); });
  }

  readTen() {
    this.reads.set([]);
    for (let n = 1; n <= 10; n++) {
      setTimeout(() => this.api.profile(this.id).subscribe(r =>
        this.reads.update(list => [...list, { n, bio: r.data?.user.bio ?? '(error)', trace: r.trace }].sort((a, b) => a.n - b.n))), n * 120);
    }
  }
}
