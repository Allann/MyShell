# Rethinking the Desktop: Working Memory and the Future of Desktop UX

*Conference talk transcript by Scott Jenson, edited for readability. Filler words, false starts and timestamps were removed. Bracketed notes describe on-stage demos and audience reactions.*

---

## Contents

1. [The desktop stagnation](#1-the-desktop-stagnation)
2. [The problem with desktop UX](#2-the-problem-with-desktop-ux)
3. [Corporate failure in innovation](#3-corporate-failure-in-innovation)
4. [Redefining user experience](#4-redefining-user-experience)
5. [The role of AI and context](#5-the-role-of-ai-and-context)
6. [Future-proofing via working memory](#6-future-proofing-via-working-memory)
7. [Prototyping new desktop ideas](#7-prototyping-new-desktop-ideas)
8. [Call to action for open source](#8-call-to-action-for-open-source)
9. [Q&A](#qa)

---

## 1. The desktop stagnation

Thank you. I'm really glad to be here.

I've been in UX design for a very long time. I've worked at Symbian, at Google and at Apple. What's fascinating about my years at Google is that I noticed a real cultural shift. Back in 2005, when I joined, we weren't evil. We were really trying to do the right thing. I worked on the Chrome team for a while, and it was filled with people who wanted nothing but open source, open web projects. Then things changed radically, so I left a few years ago.

I've made this joke a few times now, but I'm trying to atone for my sins of working for these companies. I now mentor UX designers, and I do UX design for Mastodon and for Home Assistant. So I work on open source projects, trying to squeeze a little more good UX design into open source.

I don't want to be too confrontational, but I do think open source needs a lot of UX design help. It's a challenging thing to do because most projects are understaffed and really busy. There are good reasons for that. It's not just that "you're a bunch of programmers"; that's far too simplistic.

I'm here because I gave a similar talk at Ubuntu last year. It was a small conference, a bit like this one, and the topic was fairly esoteric. I was excited to talk about it, but I didn't expect much. Then it went on YouTube and went nuts. It has over half a million views, which by YouTube standards is trivial, but by Scott standards is enormous. I've never had a talk go that viral before. It was shocking. I think I hit a nerve; there's something here that people want to talk about.

## 2. The problem with desktop UX

I want to talk specifically about desktop UX, because I think it's very different from other types of UX.

When I worked at Apple on the Finder team, the team wanted to truncate long filenames with an ellipsis, and they wanted to put the ellipsis at the end. I said, "No, you're losing too much interesting information. Put the ellipsis in the middle." They didn't have a string routine to do that, so they added one. They were very easy to work with. It's now considered one of those little attention-to-detail touches the Macintosh is known for, and frankly it's fun to see something you were part of 40 years ago still shipping.

Another small one: dragging an icon from a background window to a foreground one. On most Linux systems, the window comes forward on mouse-down. On the Macintosh, selection happens on mouse-down, but the window comes forward on mouse-up. That lets you drag things out of a window that's behind.

This is not some trivial detail about copying icons. If you talk to a Linux person, they say, "I just use the command line. What's your problem?" But it's more than copying files. It's about dragging things into applications. It's fundamentally about moving user data. Without it, you can't move data into applications as easily.

I talked about this on Mastodon two years ago, arguing that it's not an edge case. Someone from KDE replied, "Oh, that's a good idea. I just implemented it." I've forgotten who that was, so if you're here: thank you. I've been wanting to meet you for two years.

*[Applause]*

That's an example of how awesome open source can be: someone says, "That's a good idea, I'll just do it."

My big point, though, is that **the desktop has not changed in 20 years.** A lot happened in the '80s and '90s, then it stabilized and not much has changed. Yet we're doing so much more with our computers than we did 20 years ago, and I think there's room for it to grow.

Much of the UX in these systems was originally copied from Windows and Mac. KDE even says it wants to be familiar to Windows users. There's nothing wrong with that; it's a compliment. The Xerox Star influenced the Macintosh, and the Mac influenced Windows (although Windows did a terrible job of it). Then came the Linux distros, and as things matured, ideas flowed back and forth.

So what's the problem? The Linux community has leaned on Apple and Microsoft to do all the research, the testing and, frankly, the mistakes. Who wants to implement Clippy again? It's good that they go first so we can draft behind them; that's actually a smart strategy. **The problem is they're not doing anything anymore.** They've given up, to a certain extent.

I like this quote from Alan Kay: **"Perspective is worth 80 IQ points."** It's the same problem and you're the same person, but seeing the problem in a new way lets you find different solutions. That's what today's talk is about.

This is a shorter version of my earlier talk, and some of you will recognize a few slides, though I've tried to limit that. The biggest critique of the Ubuntu talk was that I didn't give specific examples, so I'm going to fix that: half of this talk is prototypes of these ideas.

## 3. Corporate failure in innovation

I think Apple really made its play in 2017. In retrospect, it's pretty clear that in 2017 Apple hated the Macintosh: the bad keyboard, removing all the ports from the MacBook Pro, letting the cheese-grater Mac Pro languish for years.

What cemented that was an ad they ran in 2017. A cute young student goes through her day doing cool things with her iPad. At the end, she's typing away in the backyard and the neighbor leans over the fence and asks, "What are you doing on your computer?" She turns and innocently says, "What's a computer?" As in, "You old person."

Apple wanted the Mac to die. They wanted the world to move over to the iPad. And guess what? It didn't. Now they're going, "Whoops, I guess the Mac is important now," and doing all sorts of things to compensate, which has caused a lot of issues.

The things they've done with the Mac have also been kind of dumb. Liquid Glass hasn't been popular, and the latest macOS has walked back a lot of it. The features they do add tend to tie the Mac closer to the iPhone. Tying you into their ecosystem isn't a bad business idea, but it's building their moat higher. It's not improving the desktop.

Microsoft is making one mistake after another: the thirsty OneDrive sign-up prompts, the Recall disaster, the end-of-life mess, ads everywhere. You all know this.

The short story is that I interviewed there eight years ago to be head of UX for Windows. It's not cool to kiss and tell, but I'll say this: you don't get a job like that by saying, "Whatever you want." You go in with an agenda. I was already saying that the desktop needed to evolve. I didn't want to blow up Windows. I understand there are hundreds of millions of users and you can't just change things and freak people out. I'm not a monster. But I wanted experiments; I wanted some additional things going on. They didn't want that, and it was clearly not a good match. I'm really glad it didn't work out.

My point is that the whole Linux community has more or less been waiting for Apple and Microsoft to take the risks, and they're not taking any more. So what are we going to do about it? **We can't patch and bug-fix our way into the future.** We have to start taking leadership ourselves.

What does that look like? Whenever I say the desktop has stalled, I get three pushbacks.

**1. "OK boomer, mobile won."** Desktop is old; just do what mobile does. Oh, my sweet young child. Of course mobile won. I'm not arguing it's small or insignificant; it's huge. It won consumers, gaming, social media and cameras. **It didn't win productivity.** You don't see companies with everyone sitting at their desks typing on their phones. Desktops are silently awesome. They have keyboards and big screens and can do amazing things, and we've almost gotten bored by it, even a bit embarrassed. We don't appreciate how good they are. We should understand why they're so good, and then what we can do to make them better.

**2. "It's a standard."** You can only do windows so many ways; it's done. No. CD-ROMs were a standard. BlackBerry, for those old enough, was a standard. They've all gone by the wayside. I'd even say the laptop is an ergonomic standard: we assume everything has to be a screen this big with a pointer, and I think other kinds of hardware are coming that could be interesting.

**3. "Don't touch my stuff."** This one comes up strongly in the tech community: "I've worked really hard to get my desktop exactly the way I want it, and if you change it, I'll be pissed." I get that. As I said, you don't want to change everything. But the world is moving. We need new tools, and we need to grow gently into some new things.

So we're in this situation where desktop UX has stopped improving, and when I raise it, many people say, "Yeah, whatever. Why would you want to do that?" I'm trying to say: no, we need to do something about this. That's the problem. Now let's get into the perspective side: how can we think about where to go next?

## 4. Redefining user experience

As I said, I don't want to create something crazy. I want incremental change. But that raises the question: what *is* UX? I think the term is massively misunderstood, especially in the tech community.

I hate the term "UI/UX" with the heat of a thousand suns. It's the stupidest term ever invented, and the UX community did it to ourselves. When I started at Apple, we called it *human interface*. As things got more involved, it became *user interface*. Then Don Norman coined *user experience*. It was the same work; we were just evolving the terms.

Then along came Figma and messed everything up. It really annoyed me, because we got a wave of visual designers, and visual design is a subset of design. Yes, I'm going to go there. They essentially said, "We're not getting enough attention, so we'll take the term you used and use it to mean something else," and confused everyone. Now there's "UI/UX," even though UX is made up of something like twelve different disciplines, and it reads as if there are only two: UI and everything else. Nobody knows what it means. Ask most people, especially managers, and they think it's pixels. UX is so much more than pixels, and that's what makes it hard to talk about. If you really want to annoy a UX designer, this works really well.

*[Laughter]*

I'm not laughing. This causes fights.

It's helpful to think of UX as having layers. There are many ways to cut it, but there are three basic ones:

- **Style:** white space, iconography, colors. Yes, the pixels.
- **Structure:** how you move through the application. What's the navigation model? How do you handle errors? How do you get in and get started? The flow through all those pixels.
- **Strategy:** the most important one, I think. Who is the user? What do they want? What's important, and what will you ignore?

The fastest way a UX designer can save your team time is to help you say no. That's hard, especially in open source, where it's hard to say no to anybody. But if you want to prioritize, it helps to have this strategy layer.

Many years ago I wrote a book called *The Simplicity Shift*, where I argued there's a layer below these, which I called **stuff** (I just liked "S" words). It's the underlying technology. If you're writing a DOS application, you're not going to write a nice Macintosh application; the technology dictates what you can do.

More importantly, after 40 years of evolution we have a huge number of expected standards: how things work, which we just assume will stick around. It's historical crust. We've accepted a lot of it without question. If we're going to fix the desktop, we have to understand this lower-level limitation and decide how to fix it. Today we just accept that mobile and desktop have this stuff and don't think about fixing it.

### Example: mobile text editing

I did some work on the Android team on fixing text editing. In one study, we showed people a sentence with two spaces and asked them to remove one. You'd think we'd asked them to do brain surgery. We asked ten people, and none of them could do it smoothly.

*[Video of a real participant]*

This is a real user, not me. It took five attempts: they tapped to the right, tapped to the left, accidentally dragged the cursor, accidentally brought up the menu, and finally got it.

We realized how bad it was when we asked people about editing and they said, "Oh, I don't do that." What do you do? "I start on mobile and finish on the desktop." Really? "Or I just select the whole thing, delete it and start over." Editing is so bad that people simply decide not to do it. I was really surprised.

The reason it's a problem is that mobile text editing is a bad copy of the desktop. So much of UX is copying other things without really understanding how they work. On mobile there's no mouse cursor, no menu bar and no command keys. All you have is a finger and a tap, so everything goes through that one action. Tap is multiplexed: it has to insert, drag, bring up a menu and more. It's just too much.

On the Android team, we invented a new long-press interaction that let you make that selection, and it worked really well. It never shipped, which is one of the reasons I left. It's a long story; buy me a beer and we'll talk about it.

## 5. The role of AI and context

The desktop has the same problem. People forget that the original Macintosh screen was a whopping 342 pixels high; smaller than many icons today. Things overlapped a lot, so we assumed windows have to overlap. Now we have giant screens, and anyone who's used a traditional window manager on a large screen gets tired. I understand why people use tiling window managers: the existing model doesn't work very well. There are all sorts of historical things we've just accepted.

Alan Kay, whom I clearly like a lot, has written a great deal about thinking about the future. He's never put these in this exact order, but he's written about all of them, so I'm stealing it. Three steps:

1. **Know your present.** What's going on right now?
2. **Don't forget your past.** Know what work has been done before; stand on the shoulders of giants.
3. **Make sure your questions are clear.** Too many people rush to solutions. You should rush to questions. If the questions are clear, the answers come out better.

Let me take these in order.

### What is the present?

What's happening on the desktop right now? I'll give you three guesses.

I didn't want this talk to be about AI, and it annoys me that I have to talk about it. There are so many cool things we could discuss, but AI sucks up all the oxygen. Almost every conversation I have back home ends up being about AI, and it's getting old.

The fascinating thing is that a lot is happening with AI on the desktop, and it's all being done in a weird way. Google has a research project called AI Pointer, where you can talk while pointing at things, and on the Googlebook you shake your cursor. They're fine; I don't want to say they're bad. But they're trying to keep the entire desktop exactly the same and sneak AI in. That's one approach.

Then there's this lovely project.

*[Laughter]*

Yes, I knew that would go over well. The problem is that people keep calling it an "AI OS," which is so irritating. It's not an AI OS. **It's basically AppleScript with a chatbot.** If it weren't by DHH, we could have a real conversation about how it's interesting. Scripting and automation at the lower levels could lead somewhere. But it's scripting lower-level system access; it's not a complete rework of the system.

And there's much more coming in this space. Apple has on-screen awareness, which tries to understand what's happening on your screen. Android has the equivalent, called AssistStructure. Even freedesktop.org is getting involved. They're all trying to understand what's on the screen so you can talk to it with a chatbot or voice prompt, which again I think misses the opportunity.

So we have a continuum. Things like Google's cursor work come in **above** the UX, and operating-system-level work comes in **below** the UX. There's nothing really in the middle, which I found fascinating. That's where I started to think something weird was happening.

## 6. Future-proofing via working memory

The glimmer that made me think something interesting was happening was this. AI moves so quickly that people forget that last summer AI seemed to be running out of steam. People were frustrated with hallucinations and weren't getting much value from it.

Then along came Claude Code, and people said, "Oh, this can actually work." It changed things because it looked down into your file system. Instead of you providing context, it got context from your files, and that let it do something more interesting. Now, whether with code or with personal knowledge in Obsidian, a lot of experimentation is going on.

I should say that I have a lot of personal problems with the frontier models. I think they're ethical and environmental disasters, and I'm not very excited by them. I'm only calling this out because everyone is talking about it.

I am excited that the Swiss government has something called **Apertus**. Has anyone heard of it? Yes. They built an entirely ethically sourced dataset and trained not only a largish model but many very small models. I don't think people appreciate how powerful small language models can be once you get past the hype. A small model can run locally, which removes a lot of the environmental issues. So I do think it's possible to talk about ethically trained small language models running locally without selling your soul to the devil.

But the key point is this: **it's not about generation, it's about context.** By embracing the desktop and using the file system, the system got better. I'd say Claude Code sits somewhere in the middle of that continuum; not far off the line, since it uses the existing file system, but I'll give it the benefit of the doubt and put it a little off the line. The question for me is: can we expand that impact? If embracing the actual desktop makes better things happen, how do we embrace it more?

### The desktop building blocks

What are the desktop's building blocks? The big ones are **windows**, **files and icons**, and the **clipboard**. There's also the mouse and keyboard, but those are input systems. What's interesting about the first three is that they let you capture, move, edit and store data. That's the foundation of what desktop UX does for users: it lets them move data around. It's the heart of direct manipulation.

But direct manipulation has a weakness: **it's completely stateless.** It's very fast and very powerful, and a skilled user can move through it quickly. But come back the next day or the next week and you're trying to figure out what happened. Copy one too many things to the clipboard? Sorry, it's gone. I call this **the curse of direct manipulation.** It's powerful, but it doesn't support you in the work you're trying to do.

I think we intuitively know this. There are something like 37 window managers for Linux, probably more. There are alternative shells, alternative file managers and alternative clipboard managers. People feel the pain; these systems aren't quite working. But the solution has been to fix each one in its own silo.

What excites me is to say this is really about **working memory**. How do I manage my data so I can remember it across all these things and actually use it? My perspective shift came from thinking about it holistically, outside the silos. So I want to move that dot off the line by asking: **what would we do to working memory to improve desktop UX?**

I want to be really clear: I want to solve this for *people* first. If AI can use it, great, but that comes later. Let's focus on building something for people.

### Remember your past

There's been great prior work. *Lifestreams* is a seminal paper from the '90s about organizing your data along a timeline. I recommend reading it. It influenced WinFS, a really cool file system built on a relational database. It stored not just the data but where you downloaded it from and who has worked on it, so a file could carry a history of what it had been through. That's what thinking outside the box means: a file system that helps you remember the journey a file has been on.

Anyone know about Nepomuk? Right. Another project very much ahead of its time.

The problem is that both projects crashed and burned. That's unfortunate, because the ideas were clever, and they live on in things like Spotlight and Baloo. But those are tiny variations on the original vision. My concern is that people see these projects as proof the ideas were wrong, which isn't the case at all. The hardware and systems of the time let the vision down. It's time to rethink these projects in light of new hardware, and maybe make them a bit simpler. These are not bad ideas.

### Ask clear questions

These are my questions; we can add others:

- **What if we designed only for large monitors?** Remember how small the original Macintosh was; people are a little freaked out when I tell them it would fit inside the screen of an iPad mini. What if we designed only for really big, widescreen monitors? It wouldn't work on laptops. I don't care; I just want to try it and see what it unlocks.
- **How can we tightly integrate the clipboard, files and windows into a more holistic concept?** What would that look like?
- **How can we capture user intent over time?**

These are the questions I'd like to see explored. As I said, focus on the questions, not the solutions.

## 7. Prototyping new desktop ideas

Now I'll show you prototypes. But I want to start with a quote from Donald Knuth: **"Premature optimization is the root of all evil."** I'm a little nervous, because technical people love finding mistakes.

*[Told he has ten minutes left]* Ten minutes? Really? I'd better speak fast.

### Prototype 1: Spatial memory, a messy, organic window manager

*[Demo: a scaled-down simulation of a widescreen display]*

Sorry it's tiny; this isn't actually a widescreen. Historically, the answer to lots of windows has been Exposé, which is what the Mac does. But if I double the number of windows, Exposé breaks down quickly and turns into a Cartesian grid. On top of that it's modal, so I can't interact with it easily, even though windows at a small size are still useful.

First, recognize that the sides of a widescreen display are hard to work on. They're good for peripheral vision but not for working. So let's move the menu bar in; having icons in the far corners is silly. Bring everything in so the central 50% is the focus area. To reinforce that, I've added a background that marks the center and treats the sides as periphery. I'm not suggesting you'd ship this background; it's just so you can see where the morphing happens.

Now I bring the windows back. If I drag a window toward the side, it shrinks as it reaches a certain spot, and I can dock it there and pull it back. I also experimented with having the window slide and morph as you drag it, but it wasn't legible, so I turned that off.

The point is that once I've moved a window to the side, it's still a window. It's still selectable and I can still use it. Not every window can do this, but now I have windows on the side that remain somewhat interactive.

I'm not against virtual desktops. Virtual desktops are used by very organized, intelligent people. I know my audience. *[Laughter]* But most consumers don't use them and can't deal with them. I'm trying to come up with something more organic, and actually a little messy.

Say this is my music player and I start playing something. Not only can I put it in this stash area and still interact with it, I'm also stealing from responsive web design, which recombines layouts at smaller sizes. As I drag it to the side, it reconfigures itself into just a button, so I can play and pause. I've turned a window into a widget.

*[Applause]*

Thank you. So the idea is a window manager that's part window manager, part Exposé, part a bunch of things together.

*[Resets the demo]*

If I grab a window and shake it, the other windows go off to the side automatically. If I double the number of windows and shake it, it scales fairly well, and even further. I think there's something to explore in a messy, organic window manager that lets me move things around and play with them. And I believe KWin could do all of this today; it's not fundamentally difficult. We just need to play with it. I'd like to build a real prototype, see how it feels, and if it doesn't feel right, try something else.

### Prototype 2: Associative memory, clipboard and files attached to a document

*[Demo: a document with a side panel of collected items]*

The next one asks: if we have a document, how could we store clipboard items and files better? This steals a page from Obsidian. If I select some text and decide I don't want to work on it right now, I can drag it into this panel. It's not just clipboard history; it's a clipboard *file* associated with this document.

I can drag multiple things in. I can bring in a file from over here. I can drag something in from a web browser. As a shortcut, I'll bring in a few more. Now this is a collection of material I've gathered for this document. If I close it and come back tomorrow, it's all still there and available.

Once I have my material gathered, a local AI can step in: "You've collected a bunch of hotels; let me organize them for you." Or I can click on the hotels and say "map these," and it creates a map I can drag into my document.

I can also split-screen it, so I can view and even edit these items alongside the document. Now we're verging on a baby version of virtual desktops, moving things back and forth. The idea is to collect this data in a way that stays useful.

*[Applause]*

### Prototype 3: Episodic memory, privacy-preserving activity history

There's so much data we could collect, and that makes people nervous, so I tried to come up with a more privacy-preserving way of doing telemetry.

*[Demo: browsing history from shopping for an e-bike]*

This is 50 websites I browsed while looking for an e-bike. Most web browsers just give you a linear list. Some give a hierarchical view, but it isn't very useful.

So I gathered only what I considered *non-content* signals: how far you scrolled, how long you stayed, whether a clipboard event happened. I didn't capture the clipboard contents, only whether you copied or pasted. Essentially, attention signals.

Then, mathematically, I convert those 50 nodes into seven. It's a very opinionated view: here was your Google search, here's everything you did, but here are the three important pages, the pages you landed on, and the one you kept. I'm not suggesting this is the user-facing UX. The goal was to gather very simple, privacy-preserving data and see whether, without AI and using only simple math, I could synthesize it down.

Then I asked: what if we had this kind of history for the whole desktop? "I was in email, then I opened a document, went and got an image, and worked in that document." It tells a story of where you spent your time.

Once you have that concept of history, you can turn it on in the previous prototype. Where did this clip come from? This part of the document. Where did this budget come from? This file manager window. Where did this map come from? Here. Once we can collect this data, we can annotate it and give it back to the user, ideally keeping it all local and private without gathering much information.

I have about two minutes left, so I have to go.

### Summary: spatial, associative and episodic memory

I don't want you to think I'm selling you on doing exactly these things. I'm exploring the space and asking: is this interesting? Is there something else we could be doing?

- **Spatial memory:** a messy, organic way of organizing your windows.
- **Associative memory:** gathering your data together so it's captured, remembered and survives a restart.
- **Episodic memory:** gathering telemetry responsibly and organizing it so it can be shown to the user in an interesting, helpful way.

That's what I'm trying to get us excited about, and these are the prototypes I want us to build.

## 8. Call to action for open source

I've been pitching this to various distros, trying to get someone excited about building these as optional side experiments.

I'll go through this quickly. Ink & Switch has a lovely model; I worked with them on a project called Upwelling. You assemble a small team, build a prototype quickly, and open-source it. **That's the superpower of open source: we can do this research in the open.**

In closing, the big thing I want is for you to understand this problem, realize how much of an issue it is, and start looking for solutions. My perspective is that working memory is a good direction. There are other perspectives, and I want to talk to people about them. The three kinds of memory are the approach I came up with, and I'd like to explore it further.

The goal of this talk is to start taking this apart. I really hope my prototypes prompt you to come to me and say, "You forgot about this," or "Let's talk about that." I'm excited that KDE cares enough about user experience that we could actually try to build something like this.

**I just want us to try, because no one else is going to, and someone has to start.** That's what I'm going to do.

Thank you very much.

*[Applause]*

---

## Q&A

I think we have time for one question. I went too long, sorry. Who wants to be the first and the last? If not, grab me afterwards. I really want to talk to people, so don't be shy.

**Audience member:** You mentioned all this memory stuff. How will this model protect against the privacy concerns Microsoft faced with Windows Recall? How do we make sure this history is accessible only to the user and can't be hacked, as could happen with Recall?

**Scott:** Yes. The biggest argument against this is that you've created the world's greatest honeypot, and everyone will go after it. That's why the telemetry idea deliberately gathers *uninteresting* information. If you're recording focus and attention signals rather than text, I think that significantly reduces the heat.

I don't want to underplay the issue; it needs more discussion. What I'd like to do is build a prototype and see whether it's a good idea first. If it is, then we talk about how to encrypt it further, because even this safer telemetry is still valuable information. So I completely agree with you.

That said, people keep their bank details on their computers today and seem okay with that, so I don't think this is a big step beyond what you already store. We just have to be very, very careful. Windows Recall's biggest mistake was how poorly they protected that data, and I think we can do a whole lot better.

---

### Editor's notes

Some names were garbled in the auto-generated captions and have been corrected based on context:

- "Iuntu" → **Ubuntu** (the venue of the earlier, viral version of this talk)
- "clawed code" / "cloud code" → **Claude Code**
- "Alan K" → **Alan Kay**; "Donald Kuth" → **Donald Knuth**
- "lif streams" → **Lifestreams**; "NPAM" → **Nepomuk**; "Belaloo" → **Baloo**
- "Incan Switch" → **Ink & Switch**
- "freedestop.org" → **freedesktop.org**; "expose" → **Exposé**

A few corrections are best guesses and worth checking against the video:

- **WinFS:** the captions don't name the relational-database file system that Lifestreams influenced.
- **Googlebook:** captioned as "the Google book shake your cursor".
- **DHH:** captioned as "DHS". The project he's referring to was shown on a slide and isn't named in the audio.
- **KWin:** captioned as "Whand". This could also be **Wayland**.
