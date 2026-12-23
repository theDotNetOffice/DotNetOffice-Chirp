-- DotNetOffice Chirp: schema + sample data (runs once, the first time the PostgreSQL container starts)
-- 20,000 users (20 celebrities), ~1.7 million follows, 200,000 posts. Takes about 30-60 seconds.

CREATE TABLE users (
    id            int PRIMARY KEY,
    handle        text NOT NULL,
    name          text NOT NULL,
    bio           text NOT NULL DEFAULT '',
    followers     int  NOT NULL DEFAULT 0,
    is_celebrity  boolean NOT NULL DEFAULT false
);

CREATE TABLE posts (
    id          bigserial PRIMARY KEY,
    author_id   int NOT NULL REFERENCES users(id),
    text        text NOT NULL,
    likes       int NOT NULL DEFAULT 0,
    created_at  timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE follows (
    follower_id int NOT NULL,
    followee_id int NOT NULL,
    PRIMARY KEY (follower_id, followee_id)
);

-- ---------- users ----------
INSERT INTO users (id, handle, name, bio, is_celebrity)
SELECT i,
       CASE WHEN i <= 20 THEN (ARRAY['cricketlegend','bollywoodstar','techguru','newsdaily','foodqueen','travelbug','musicmaestro','fitcoach','gamerpro','startupceo',
                                     'chessmaster','stockwizard','cloudarchitect','memeking','bookworm','photographer','scienceguy','fashionista','comedyclub','dotnetoffice'])[i]
            ELSE 'user' || i END,
       CASE WHEN i <= 20 THEN initcap(replace((ARRAY['Cricket Legend','Bollywood Star','Tech Guru','News Daily','Food Queen','Travel Bug','Music Maestro','Fit Coach','Gamer Pro','Startup CEO',
                                     'Chess Master','Stock Wizard','Cloud Architect','Meme King','Book Worm','Photographer','Science Guy','Fashionista','Comedy Club','The DotNet Office'])[i], '_', ' '))
            ELSE (ARRAY['Aarav','Vivaan','Aditya','Diya','Ananya','Ishaan','Meera','Kabir','Saanvi','Arjun','Riya','Rohan','Zoya','Tara','Neha','Kunal','Pooja','Rahul','Sneha','Vikram'])[1 + (i % 20)]
                 || ' ' || (ARRAY['Sharma','Verma','Iyer','Reddy','Khan','Patel','Nair','Gupta','Das','Singh'])[1 + ((i / 20) % 10)] END,
       CASE WHEN i <= 20 THEN 'Verified · millions of fans' ELSE 'Developer · coffee · cricket' END,
       i <= 20
FROM generate_series(1, 20000) AS i;

-- ---------- follows: everyone follows ~80 normal users + 5 celebrities ----------
INSERT INTO follows (follower_id, followee_id)
SELECT u, 21 + floor(random() * 19980)::int
FROM generate_series(1, 20000) AS u, generate_series(1, 80)
ON CONFLICT DO NOTHING;

INSERT INTO follows (follower_id, followee_id)
SELECT u, 1 + floor(random() * 20)::int
FROM generate_series(21, 20000) AS u, generate_series(1, 5)
ON CONFLICT DO NOTHING;

DELETE FROM follows WHERE follower_id = followee_id;

UPDATE users u SET followers = c.n
FROM (SELECT followee_id, count(*) AS n FROM follows GROUP BY followee_id) c
WHERE c.followee_id = u.id;

-- ---------- posts: 200,000 over the last 7 days, celebrities post more and get more likes ----------
INSERT INTO posts (author_id, text, likes, created_at)
SELECT CASE WHEN random() < 0.05 THEN 1 + floor(random() * 20)::int ELSE 21 + floor(random() * 19980)::int END AS author,
       (ARRAY['Just shipped a new feature 🚀','Coffee first, code later ☕','Who else is watching the match tonight? 🏏',
              'Redis made our API 50x faster','Hot take: tabs > spaces','Learning system design one short at a time',
              'Weekend plans: debugging production','My cache hit ratio is 98% and I am proud','Interview tomorrow, wish me luck!',
              'PostgreSQL never lets me down','Angular + ASP.NET Core = ❤️','Caching is hard. Invalidation is harder.',
              'Monday standup in 5 minutes','New blog post on dotnetoffice.com','Tried the new biryani place, 10/10'])[1 + floor(random() * 15)::int]
       || ' #' || (ARRAY['dotnet','caching','redis','angular','cricket','coding','systemdesign','food','travel','music'])[1 + floor(random() * 10)::int],
       0,
       now() - (random() * interval '7 days')
FROM generate_series(1, 200000);

UPDATE posts SET likes = CASE WHEN author_id <= 20 THEN floor(random() * 50000)::int ELSE floor(random() * random() * 500)::int END;

-- ---------- indexes ----------
CREATE INDEX ix_posts_author_created ON posts (author_id, created_at DESC);
CREATE INDEX ix_posts_created ON posts (created_at DESC);
CREATE INDEX ix_follows_followee ON follows (followee_id);

ANALYZE;
