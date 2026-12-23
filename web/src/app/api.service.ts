import { Injectable, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse, HttpHeaders, HttpResponse } from '@angular/common/http';
import { Observable, catchError, map, of } from 'rxjs';

export interface User { id: number; handle: string; name: string; bio: string; followers: number; isCelebrity: boolean; }
export interface FeedItem { id: number; text: string; likes: number; createdAt: string; authorId: number; authorHandle: string; authorName: string; authorIsCelebrity: boolean; comments: number; retweets: number; }
export interface Comment { id: number; postId: number; authorId: number; authorName: string; authorHandle: string; text: string; createdAt: string; }
export interface Profile { user: User; postCount: number; following: number; }
export interface HomePage { me: Profile | null; feed: FeedItem[]; trending: FeedItem[]; whoToFollow: User[]; notes: string[]; }
export interface StepInfo { step: number; name: string; instance: string; cache: string; }

/** What the server told us about one request (from the X-Cache / X-Served-By / X-Elapsed-Ms headers). */
export interface Trace { call: string; status: number; cache: string; server: string; serverMs: number; totalMs: number; }
export interface Result<T> { data: T | null; trace: Trace; }

@Injectable({ providedIn: 'root' })
export class ApiService {
  readonly userId = signal<number>(Number(localStorage.getItem('chirp-user') ?? 21));
  readonly lastTraces = signal<Trace[]>([]);

  constructor(private http: HttpClient) {}

  setUser(id: number) { this.userId.set(id); localStorage.setItem('chirp-user', String(id)); }

  private headers() { return new HttpHeaders({ 'X-User-Id': String(this.userId()) }); }

  private wrap<T>(call: string, obs: Observable<HttpResponse<T>>): Observable<Result<T>> {
    const start = performance.now();
    const trace = (status: number, h: HttpHeaders | null): Trace => ({
      call, status,
      cache: h?.get('X-Cache') ?? '-',
      server: h?.get('X-Served-By') ?? '-',
      serverMs: Number(h?.get('X-Elapsed-Ms') ?? 0),
      totalMs: Math.round(performance.now() - start)
    });
    return obs.pipe(
      map(r => ({ data: r.body, trace: trace(r.status, r.headers) })),
      catchError((e: HttpErrorResponse) => of({ data: null as T | null, trace: trace(e.status, e.headers) })),
      map(res => { this.lastTraces.update(t => [res.trace, ...t].slice(0, 8)); return res; })
    );
  }

  get<T>(url: string) { return this.wrap<T>('GET ' + url, this.http.get<T>(url, { observe: 'response', headers: this.headers() })); }
  post<T>(url: string, body: unknown) { return this.wrap<T>('POST ' + url, this.http.post<T>(url, body, { observe: 'response', headers: this.headers() })); }
  put<T>(url: string, body: unknown) { return this.wrap<T>('PUT ' + url, this.http.put<T>(url, body, { observe: 'response', headers: this.headers() })); }

  step() { return this.get<StepInfo>('/api/step'); }
  feed() { return this.get<FeedItem[]>(`/api/feed/${this.userId()}`); }
  trending() { return this.get<FeedItem[]>('/api/trending'); }
  home() { return this.get<HomePage>(`/api/home/${this.userId()}`); }
  profile(id: number) { return this.get<Profile>(`/api/users/${id}`); }
  postById(id: number) { return this.get<FeedItem>(`/api/posts/${id}`); }
  randomUser() { return this.get<{ id: number }>('/api/users/random'); }
  createPost(text: string) { return this.post<{ id: number }>('/api/posts', { authorId: this.userId(), text }); }
  like(id: number) { return this.post<void>(`/api/posts/${id}/like`, {}); }
  retweet(id: number) { return this.post<{ retweets: number | null }>(`/api/posts/${id}/retweet`, { userId: this.userId() }); }
  comments(id: number) { return this.get<Comment[]>(`/api/posts/${id}/comments`); }
  addComment(id: number, text: string) { return this.post<{ id: number }>(`/api/posts/${id}/comments`, { authorId: this.userId(), text }); }
  updateBio(id: number, bio: string) { return this.put<void>(`/api/users/${id}/bio`, { bio }); }
  warm() { return this.post<{ warmed: number }>('/api/admin/warm', {}); }
  flush() { return this.post<unknown>('/api/admin/flush', {}); }

  metrics(instance: 'm1' | 'm2') {
    return this.http.get<any>(`/${instance}/api/metrics`).pipe(catchError(() => of(null)));
  }
}
