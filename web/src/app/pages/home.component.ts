import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService, Comment, FeedItem, Trace, User } from '../api.service';

@Component({
  selector: 'app-home',
  imports: [FormsModule, DatePipe, DecimalPipe, RouterLink],
  template: `
  <div class="cols">
    <section class="center">
      <div class="card composer">
        <textarea [(ngModel)]="text" maxlength="280" placeholder="What's happening?"></textarea>
        <div class="row">
          <span class="muted small">{{ text.length }}/280</span>
          <span class="grow"></span>
          <button (click)="chirp()" [disabled]="!text.trim()">Chirp</button>
        </div>
      </div>

      <div class="toolbar">
        <h2>Home</h2>
        <span class="grow"></span>
        <button class="ghost" (click)="loadFeed()">↻ Refresh feed</button>
        <button class="ghost" (click)="loadHome()">⚡ Load whole page (/api/home)</button>
      </div>
      @if (feedTrace(); as t) { <div class="tracebar"><span class="badge" [class]="t.cache">{{ t.cache }}</span> {{ t.call }} · <b>{{ t.totalMs }} ms</b> · {{ t.server }} @if (t.status >= 400 || t.status === 0) { <span class="err">· {{ t.status || 'network error' }}</span> }</div> }
      @if (notes().length) { <div class="notes">@for (n of notes(); track $index) { <div>ℹ {{ n }}</div> }</div> }

      @for (p of feed(); track p.id) {
        <article class="card post">
          <div class="avatar" [style.background]="color(p.authorId)">{{ p.authorName[0] }}</div>
          <div class="body">
            <div class="who"><a [routerLink]="['/profile', p.authorId]"><b>{{ p.authorName }}</b></a>
              @if (p.authorIsCelebrity) { <span class="verified">✔</span> }
              <span class="muted">&#64;{{ p.authorHandle }} · {{ p.createdAt | date:'d MMM, HH:mm' }}</span></div>
            <div class="text">{{ p.text }}</div>
            <div class="actions">
              <button class="act" [class.on]="open() === p.id" (click)="toggleComments(p)">💬 {{ p.comments | number }}</button>
              <button class="act rt" [class.on]="retweeted().has(p.id)" (click)="retweet(p)">🔁 {{ p.retweets | number }}</button>
              <button class="act like" [class.on]="liked().has(p.id)" (click)="like(p)">{{ liked().has(p.id) ? '❤️' : '♡' }} {{ p.likes | number }}</button>
              <span class="grow"></span><span class="muted small">post #{{ p.id }}</span>
            </div>
            @if (open() === p.id) {
              <div class="comments">
                <div class="row"><input [(ngModel)]="reply" maxlength="280" placeholder="Post your reply" (keyup.enter)="addComment(p)"><button (click)="addComment(p)" [disabled]="!reply.trim()">Reply</button></div>
                @if (commentTrace(); as t) { <div class="tracebar small"><span class="badge" [class]="t.cache">{{ t.cache }}</span> {{ t.call }} · {{ t.totalMs }} ms · {{ t.server }}</div> }
                @for (c of comments(); track c.id) {
                  <div class="comment"><div class="avatar sm" [style.background]="color(c.authorId)">{{ c.authorName[0] }}</div>
                    <div><b>{{ c.authorName }}</b> <span class="muted small">&#64;{{ c.authorHandle }} · {{ c.createdAt | date:'d MMM, HH:mm' }}</span><div class="small">{{ c.text }}</div></div></div>
                } @empty { <div class="muted small">No replies yet. Be the first!</div> }
              </div>
            }
          </div>
        </article>
      } @empty { <div class="card muted">No posts loaded.</div> }
    </section>

    <aside class="right">
      <div class="card">
        <div class="row"><h3>🔥 Trending</h3><span class="grow"></span><button class="ghost small" (click)="loadTrending()">↻</button></div>
        @if (trendTrace(); as t) { <div class="tracebar small"><span class="badge" [class]="t.cache">{{ t.cache }}</span> {{ t.totalMs }} ms · {{ t.server }}</div> }
        @for (p of trending(); track p.id; let i = $index) {
          <div class="trend"><span class="muted">{{ i + 1 }}</span> <div><b>{{ p.authorName }}</b> <span class="muted small">♡ {{ p.likes | number }}</span><div class="small">{{ p.text }}</div></div></div>
        }
      </div>

      <div class="card">
        <h3>🔎 Open a post by ID</h3>
        <div class="row"><input [(ngModel)]="postId" type="number" placeholder="e.g. 12345 or 99999999"><button (click)="openPost()">Open</button></div>
        @if (postTrace(); as t) {
          <div class="tracebar small"><span class="badge" [class]="t.cache">{{ t.cache }}</span> {{ t.status === 404 ? '404 not found' : t.status }} · {{ t.totalMs }} ms · {{ t.server }}</div>
        }
        @if (post(); as p) { <div class="small"><b>{{ p.authorName }}</b>: {{ p.text }}</div> }
      </div>

      @if (who().length) {
        <div class="card"><h3>Who to follow</h3>
          @for (u of who(); track u.id) { <div class="small"><b>{{ u.name }}</b> <span class="muted">&#64;{{ u.handle }}</span></div> }
        </div>
      }
    </aside>
  </div>
  `
})
export class HomeComponent implements OnInit {
  api = inject(ApiService);
  feed = signal<FeedItem[]>([]);
  trending = signal<FeedItem[]>([]);
  who = signal<User[]>([]);
  notes = signal<string[]>([]);
  post = signal<FeedItem | null>(null);
  feedTrace = signal<Trace | null>(null);
  trendTrace = signal<Trace | null>(null);
  postTrace = signal<Trace | null>(null);
  liked = signal(new Set<number>());
  retweeted = signal(new Set<number>());
  open = signal<number | null>(null);
  comments = signal<Comment[]>([]);
  commentTrace = signal<Trace | null>(null);
  text = '';
  reply = '';
  postId: number | null = null;

  ngOnInit() { this.loadFeed(); this.loadTrending(); }

  loadFeed() {
    this.notes.set([]);
    this.api.feed().subscribe(r => { this.feedTrace.set(r.trace); this.feed.set(r.data ?? []); });
  }

  loadTrending() { this.api.trending().subscribe(r => { this.trendTrace.set(r.trace); this.trending.set(r.data ?? []); }); }

  loadHome() {
    this.api.home().subscribe(r => {
      this.feedTrace.set(r.trace);
      if (r.data) {
        this.feed.set(r.data.feed); this.trending.set(r.data.trending);
        this.who.set(r.data.whoToFollow); this.notes.set(r.data.notes);
      }
    });
  }

  openPost() {
    if (this.postId == null) return;
    this.api.postById(this.postId).subscribe(r => { this.postTrace.set(r.trace); this.post.set(r.data); });
  }

  chirp() {
    const t = this.text.trim();
    if (!t) return;
    this.api.createPost(t).subscribe(r => {
      this.text = '';
      // show my new chirp at the top right away (like Twitter), then load it from the server
      if (r.data) this.api.postById(r.data.id).subscribe(x => { if (x.data) this.feed.update(f => [x.data!, ...f]); });
    });
  }

  private bump(id: number, f: (p: FeedItem) => FeedItem) { this.feed.update(list => list.map(p => p.id === id ? f(p) : p)); }

  like(p: FeedItem) {
    if (this.liked().has(p.id)) return;
    this.liked.update(s => new Set(s).add(p.id)); this.bump(p.id, x => ({ ...x, likes: x.likes + 1 }));
    this.api.like(p.id).subscribe();
  }

  retweet(p: FeedItem) {
    if (this.retweeted().has(p.id)) return;
    this.retweeted.update(s => new Set(s).add(p.id)); this.bump(p.id, x => ({ ...x, retweets: x.retweets + 1 }));
    this.api.retweet(p.id).subscribe();
  }

  toggleComments(p: FeedItem) {
    if (this.open() === p.id) { this.open.set(null); return; }
    this.open.set(p.id); this.comments.set([]); this.reply = '';
    this.api.comments(p.id).subscribe(r => { this.commentTrace.set(r.trace); this.comments.set(r.data ?? []); });
  }

  addComment(p: FeedItem) {
    const t = this.reply.trim();
    if (!t) return;
    this.api.addComment(p.id, t).subscribe(() => {
      this.reply = ''; this.bump(p.id, x => ({ ...x, comments: x.comments + 1 }));
      this.api.comments(p.id).subscribe(r => { this.commentTrace.set(r.trace); this.comments.set(r.data ?? []); });
    });
  }

  color(id: number) { return `hsl(${(id * 47) % 360} 70% 45%)`; }
}
