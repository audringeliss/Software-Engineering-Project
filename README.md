## **Guess Who?**
is a multiplayer web game where players try to guess a hidden person or object by asking questions and receiving True/False (T/F) answers.

The application solves the problem of making a traditional guessing game easily accessible online (for everyone). Instead of needing a physical game and being in the same location, players will be able to play together through a web browser.

The main goals of this project are:

- Provide a simple and intuitive online guessing game.
- Allow two (or more) players to play the same game remotely.
- Give players different categories to choose from.
- Make the game easy to understand through a clear UI.
- Provide player accounts and statistics.

## Short video

This video gives you a first look at our application, showcasing its main features, how it works, and the experience it offers users.

[Watch the video here]((https://www.youtube.com/watch?v=CwbvAq7x8dk)).

## Team information

- **Company name** - ***LAG Inc.***
- **Product name** - ***Guess Who?***
- **Team leader** - Audringa Daškevičiūtė
- **Team members**:

  Audringa Daškevičiūtė (*audringeliss*) - Lead Backend Engineer, Lead UI/UX Designer, Systems Engineer

  Laura Kanapienytė (*laurakanap*) - Lead Full Stack Engineer, Systems Engineer

## Feature Roadmap

The development of the application is divided into three main versions:

1. Alpha
2. Beta
3. Final

Each version builds upon the functionality of the previous version.

### **Alpha version**

**Backend**:

- Basic "***Guess Who?***" game logic.
- Question submission.
- True/False answer system.
- More than one category: People, Animals, etc.

**UI**:

- Text fields.
- Buttons (T/F).
- Question submission field.
- Game card flipping.
- Basic game information.
- Easy to understand user interface and usage.

The Alpha version should demonstrate that the fundamental question -> answer game mechanic works through a web interface and that the idea of this project can actually become a real product.

### **Beta version**

Everything that Alpha version has plus:

**Backend**:

- Two-player game sessions.
- Connection between two players (servers, like "***Kahoot!***").
- Turn management.
- Shared game state and information.
- Separate data collection per game session.
- Player accounts.
- Validation for player account.
- Relational database.

**UI**:

- Game start section.
- Improved category selection.
- Current player indicator.
- Result screen.
- Sign in and log in application.
- Validation for player account and for different input fields.
- Better web interface visual design.

The Beta version should allow two players to complete a full "***Guess Who?***" game using different categories and an improved user interface.

### **Final version**

Everything that Beta version has plus:

**Backend**:

- More categories.
- More people and objects.
- Timed Q&A.
- Larger selection of possible targets (18-27 per category).
- Multiple simultaneous game sessions with the same opponent(-s).
- Individual player statistics.
- 3+ players in a single game matches.
- Disconnection handling.

**UI**:

- Improved main menu.
- Improved category selection.
- Improved person/object (target) selection.
- Improved Q&A interface.
- Game progress information (question count, number of open cards on opponents front and etc.).
- Responsive design.
- Easy to understand statistics.

The Final version should provide a complete multiplayer "***Guess Who?***" web application with multiple categories, server-based multiplayer, comprehensive UI, complete game functionality, player accounts and statistics.

### Possible "Guess Who?" categories 
Categories will be chosen from the following list:

| Nr.    | Category                             | Examples                                          |
|--------|--------------------------------------|---------------------------------------------------|
| 1      | Animals                              | Cat, Dog, Cow, Turtle, Fish                       |
| 2      | Apps & Artificial Inteligence tools  | Facebook, Threads, ChatGPT, Claude                |
| 3      | Cartoon Network                      | Ben Ten, Steven Universe, Buttercup               |
| 4      | Celebrities                          | Dua Lipa, Keanu Reeves, Tom Holland               |
| 5      | Children's Animation Characters      | Spongebob Squarepants, Hello Kitty, Mickey Mouse  |
| 6      | Countries                            | Lithuania, Sweden, Italy, Brazil                  |
| 7      | Disney                               | Buzz, Stich, McQueen, Cruella de Vil              |
| 8      | Games (characters)                   | Minecraft, Stardew Valley, Counter Strike, GTA    |
| 9      | MARVEL x DC                          | Spider-man, Thor, Batman, Wonder Woman            |
| 10     | Mythical creatures                   | Dragon, Cyclops, Goblin, Unicorn                  |
| 11     | People                               | Jeniffer, Alex, Jack, Abigail                     |
| 12     | Pokémon                              | Pikachu, Eevee, Jigglypuff, Bulbasaur             |
|        | *still thinking of different categories so that there is more variety |                  |

## Technology Stack

**Backend:**

- **ASP.NET Core** – main server-side framework responsible for the application logic and API.
- **C#** – primary programming language used for the backend.
- **SignalR** – handles real-time, two-way WebSocket communication.
- **Entity Framework Core with SQLite** – relational storage for accounts, rooms, players, game sessions, and question history. The database is stored at `GuessWho.Server\guesswho.db`; migrations are applied automatically when the server starts.

**Frontend:**

- **React** – builds the user interface and interactive game components.
- **TypeScript / JavaScript** – used for React development.
- **HTML & CSS** – used for application structure and styling.

## Getting Started (Fresh Clone)

### Prerequisites

* **.NET SDK** (matching the `GuessWho.Server` target framework)
* **Node.js and npm**
* **Git**

### 1. Clone the Repository

Open a terminal and clone the project into a new folder:

```bash
git clone <https://github.com/audringeliss/Software-Engineering-Project.git> guess-who
cd guess-who\Software-Engineering-Project
```

### 2. Start the Backend (ASP.NET Core + SQLite)

Restore dependencies and start the server:

```bash
dotnet restore
dotnet run --project GuessWho.Server
```

On startup, Entity Framework Core applies migrations automatically and creates the SQLite database at `GuessWho.Server\guesswho.db` if it does not exist yet.

### 3. Start the Frontend (React)

Open a second terminal window, install dependencies, and start the client dev server:

```bash
cd guesswho.client
npm install
npm run dev
```

Open the local URL shown in the frontend terminal (for example, the Vite dev server address) in your browser to start using the app.

You can open it by pressing the link while holding down `ctrl` on your keyboard.

## How to Play (New Player Guide)

### 1. Sign In or Create an Account

- Open **Guess Who?** in your browser.
- Create a new player account or log in to an existing one so your match history and personal statistics are saved automatically.

### 2. Create or Join a Game Room

- **Create a room:** Select **New Game**, adjust room settings (number of players, game mode), and share the room/invite code with your opponent or group.
- **Join a room:** Enter an existing room code to join a match with other players.
- Wait until the match starts.

### 3. Pick Your Hidden Target

- Choose a category (such as *Animals*, *People*, *Countries*, *Disney*, *Pokémon*, and more) and suggest it to other players.
- Once the game starts, select the hidden person, character, or object on your board that your opponent(s) will try to guess.
- Watch the room status and turn indicator to see when the Q&A phase begins.

### 4. Ask, Answer, and Narrow Down Cards

- **When it is your turn to ask:** Submit a **True/False** question about your opponent's hidden target.
- **When it is your turn to answer:** Read the question carefully and select **True** or **False**.
- **Flip cards on your board:** Use the answers to close/flip cards that no longer match the clues, and track your progress using the question counter and remaining cards indicator.
- **Watch the turn timer:** Timed Q&A turns advance automatically if time runs out, so submit your question or answer before the timer expires.

### 5. Make Your Final Guess and Check Your Stats

- When you are confident about the hidden target, select your **final guess** from the available cards.
- The system checks your guess and displays whether you **won** or **lost**.
- Your result is saved to your account, where you can review updated statistics or start a rematch.

### Quick Tips

- **Follow on-screen prompts:** If an action fails due to invalid input, a turn conflict, or a temporary connection issue, follow the banner instructions (such as retrying or refreshing) instead of clicking repeatedly.
- **Reconnecting:** If you refresh or briefly disconnect during a match, rejoin promptly so you can continue your session.
  
## End-to-end user scenario

The player opens the "***Guess Who?***" website and creates or logs into their account. They select *New Game*, choose a category (for example, People or Objects), and invite another player to join. Both players select a person or object that the other player will have to guess. The first player asks a question about the opponent's hidden target. The question should have a True/False answer. The opponent receives the question and selects *True* or *False*. The answer is then shown to the asking player who can now close those options that they think are not going to be their opponents chosen target. Players continue asking and answering questions until one player is confident about the hidden target. The player selects their *final guess* from the available people or objects. The system checks the guess and displays whether the player *won* or *lost*. The game result is saved to the player's *account* and *statistics*.