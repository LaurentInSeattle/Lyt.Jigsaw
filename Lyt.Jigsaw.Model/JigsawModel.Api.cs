namespace Lyt.Jigsaw.Model;

using static Lyt.Persistence.FileManagerModel;

public sealed partial class JigsawModel : ModelBase
{
    public bool IsPuzzleDirty { get; private set; }

    public bool IsGameActive { get; private set; }

    public void GameIsActive(bool isActive = true) => this.IsGameActive = isActive;

    public Game? NewGame(
        byte[] imageBytes, byte[] thumbnailBytes,
        int imagePixelHeight, int imagePixelWidth,
        PuzzleImageSetup setup,
        PuzzleParameters puzzleParameters)
    {
        try
        {
            var puzzle = new Puzzle(this.Logger);
            puzzle.Setup(setup, puzzleParameters);
            this.Statistics.TotalGamesStarted += 1;
            if (puzzle.PieceCount > this.Statistics.MaxPieceCount)
            {
                this.Statistics.MaxPieceCount = puzzle.PieceCount;
            }

            var game = new Game(puzzle, puzzleParameters);
            this.Game = game;
            this.Game.PieceCount = puzzle.PieceCount;
            this.Game.Puzzle = puzzle;
            this.SavePuzzle();
            this.SaveImages(imageBytes, thumbnailBytes);
            this.SaveGame();
            this.timeoutTimer.Start();
            return game;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Save, Exception thrown: " + ex);
            return null;
        }
    }

    #region In-Game Puzzle Actions 

    public void PuzzleIsActive() => this.timeoutTimer.ResetTimeout();

    public void ResumePlaying()
    {
        if (this.Game is null)
        {
            return;
        }

        var puzzle = this.Game.Puzzle;
        if (puzzle is null)
        {
            return;
        }

        if ( this.Game.PieceCount == 0)
        {
            this.Game.PieceCount = puzzle.PieceCount;
        }

        var now = DateTime.Now;
        this.Game.LastPlayed = now;
        this.StartedPlay = now;
    }

    public void PausePlaying()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return;
        }

        var now = DateTime.Now;
        TimeSpan playedThisSession = now - this.StartedPlay;
        this.Game.Played += playedThisSession;
        this.Statistics.TotalTimePlayed += playedThisSession;

        if (this.Game.Played > this.Statistics.LongestGameTimePlayed)
        {
            this.Statistics.LongestGameTimePlayed = this.Game.Played;
            this.Statistics.LongestGameDate = now;
            this.Statistics.LongestGamePieceCount = this.Game.Puzzle.PieceCount;
        }
    }

    public bool IsPuzzleComplete()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return false;
        }

        bool isComplete = this.Game.Puzzle.IsComplete;
        if (isComplete)
        {
            this.Statistics.TotalGamesCompleted += 1;
            this.SavePuzzle();
            this.SaveGame();
            this.timeoutTimer.Stop();
            new PuzzleChangedMessage(PuzzleChange.Complete).Publish();
        }

        return isComplete;
    }

    public bool SetPuzzleBackground(double value) =>
        this.ActionPuzzle(puzzle =>
        {
            puzzle.Background = value;
            new PuzzleChangedMessage(PuzzleChange.Background, value).Publish();
            return true;
        });

    public void ProvidePuzzleHint()
    {
        this.ActionPuzzle(puzzle =>
        {
            bool gotHint = puzzle.ProvideHint();
            if (gotHint)
            {
                int progress = puzzle.Progress();

                // Null checked by ActionPuzzle
                this.Game!.HintsUsed += 1;
                this.Game!.Progress = progress;
                this.Statistics.TotalHintsUsed += 1;
                new PuzzleChangedMessage(PuzzleChange.Hint).Publish();
                new PuzzleChangedMessage(PuzzleChange.Progress, progress).Publish();
            }

            return gotHint;
        });
    }

    public bool CheckForPuzzleSnaps(Piece piece) =>
        this.ActionPuzzle(puzzle =>
        {
            bool hasMoves = puzzle.CheckForSnaps(piece);
            this.IsPuzzleDirty = hasMoves || this.IsPuzzleDirty;
            if (hasMoves)
            {
                int moves = puzzle.Moves.Count;
                this.Statistics.TotalPiecesSnapped += moves;
                this.IsPuzzleComplete();
                new PuzzleChangedMessage(PuzzleChange.Progress, puzzle.Progress()).Publish();
            }

            return hasMoves;
        });

    public bool RotatePuzzlePiece(Piece piece, bool isCCW) =>
        this.ActionPuzzle(puzzle =>
        {
            if (piece.IsGrouped)
            {
                piece.Group.Rotate(piece, isCCW);
            }
            else
            {
                piece.Rotate(isCCW);
            }

            if (piece.RotationSteps == 0)
            {
                this.Statistics.TotalPiecesRotated += 1;
            }

            return true;
        });

    public bool MovePuzzlePieceTo(Piece piece, double x, double y) =>
        this.ActionPuzzle(puzzle =>
        {
            piece.MoveTo(x, y);
            return true;
        });

    public List<Piece> GetPuzzleMoves()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return [];
        }

        return this.Game.Puzzle.GetMoves();
    }

    public int GetPuzzleProgress()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return 0;
        }

        return this.Game.Puzzle.Progress();
    }

    private bool ActionPuzzle(Func<Puzzle, bool> action)
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return false;
        }

        this.IsPuzzleDirty = true;
        this.timeoutTimer.ResetTimeout();
        lock (this.Game.Puzzle)
        {
            return action(this.Game.Puzzle);
        }
    }

    #endregion In-Game Puzzle Actions 

    #region Load and Save 

    public byte[]? LoadGame(string gameKey)
    {
        try
        {
            // Load from disk and deserialize
            string gameName = Game.GameNameFromKey(gameKey);
            var fileId = new FileId(Area.User, Kind.Json, gameName);
            var jsonTypeInfo = AppJsonContext.Default.Game;
            var game =
                this.fileManager.Load<Game>(fileId, jsonTypeInfo) ??
                throw new Exception("Failed to deserialize");

            this.Game = game;
            if (this.LoadPuzzle(out Puzzle? puzzle) && (puzzle is not null))
            {
                this.Game.Puzzle = puzzle;
            }
            else
            {
                throw new Exception("Failed to load puzzle for game: " + gameName);
            }

            byte[]? imageBytes = this.LoadImage();
            if ((imageBytes is null) || (imageBytes.Length < 256))
            {
                throw new Exception("Failed to read image from disk: " + gameName);
            }

            this.timeoutTimer.Start();

            Debug.WriteLine("Game Loaded");
            return imageBytes;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Load, Exception thrown: " + ex);
            return null;
        }
    }

    // Replicate the puzzle completion state to the game so that we have it 
    // to show in game lists without having to load the entire puzzle
    private void ReplicatePuzzleState()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return;
        }

        this.Game.IsCompleted = this.Game.Puzzle.IsComplete;
        this.Game.Progress = this.Game.Puzzle.Progress();
    }

    public bool SaveGame()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return false;
        }

        try
        {
            lock (this.Game)
            {
                this.ReplicatePuzzleState();

                // Serialize and save to disk
                var fileId = new FileId(Area.User, Kind.Json, this.Game.GameName);
                var jsonTypeInfo = AppJsonContext.Default.Game;
                this.fileManager.Save(fileId, this.Game, jsonTypeInfo);

                if (this.SavedGames.ContainsKey(this.Game.Name))
                {
                    this.SavedGames[this.Game.Name] = this.Game;
                }
                else
                {
                    this.SavedGames.Add(this.Game.Name, this.Game);
                }
            }

            Debug.WriteLine("Game Saved");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Save, Exception thrown: " + ex);
            return false;
        }
    }

    public bool DeleteGame(string key, out string message)
    {
        message = string.Empty;
        if (this.Game is not null && this.IsGameActive)
        {
            if (this.Game.Name == key)
            {
                // Cannot delete the game that is currently loaded
                message = "Cannot delete the game that is currently loaded.";
                return false;
            }
        }

        try
        {
            // Delete from disk the four files 
            var fileId = new FileId(Area.User, Kind.Json, Game.GameNameFromKey(key));
            this.fileManager.Delete(fileId);
            fileId = new FileId(Area.User, Kind.JsonCompressed, Game.PuzzleNameFromKey(key));
            this.fileManager.Delete(fileId);
            fileId = new FileId(Area.User, Kind.Binary, Game.ImageNameFromKey(key));
            this.fileManager.Delete(fileId);
            fileId = new FileId(Area.User, Kind.Binary, Game.ThumbnailNameFromKey(key));
            this.fileManager.Delete(fileId);

            // Clear in memory data 
            this.SavedGames.Remove(key);
            this.ThumbnailCache.Remove(key);

            Debug.WriteLine("Game Deleted");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Delete, Exception thrown: " + ex);
            message = "Delete, Exception thrown: " + ex.Message;
            return false;
        }
    }

    public bool SavePuzzle()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return false;
        }

        try
        {
            lock (this.Game.Puzzle)
            {
                this.ReplicatePuzzleState();

                // Serialize and save to disk, puzzle is NOT dirty 
                var fileId = new FileId(Area.User, Kind.JsonCompressed, this.Game.PuzzleName);
                var jsonTypeInfo = AppJsonContext.Default.Puzzle;
                this.fileManager.Save(fileId, this.Game.Puzzle, jsonTypeInfo);
                this.IsPuzzleDirty = false;
            }

            Debug.WriteLine("Puzzle Saved");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Save, Exception thrown: " + ex);
            return false;
        }
    }

    private bool SaveImages(byte[] imageBytes, byte[] thumbnailBytes)
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return false;
        }

        try
        {
            // Save to disk 
            var fileIdImage = new FileId(Area.User, Kind.Binary, this.Game.ImageName);
            this.fileManager.SaveBinary(fileIdImage, imageBytes);
            var fileIdThumbnail = new FileId(Area.User, Kind.Binary, this.Game.ThumbnailName);
            this.fileManager.SaveBinary(fileIdThumbnail, thumbnailBytes);

            Debug.WriteLine("Images Saved");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Save, Exception thrown: " + ex);
            return false;
        }
    }

    private byte[]? LoadImage()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return null;
        }

        try
        {
            // Load from disk 
            var fileIdImage = new FileId(Area.User, Kind.Binary, this.Game.ImageName);
            byte[] imageBytes = this.fileManager.LoadBinary<byte[]>(fileIdImage);

            Debug.WriteLine("Image Loaded");
            return imageBytes;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Save, Exception thrown: " + ex);
            return null;
        }
    }

    public byte[]? GetThumbnail(string name)
    {
        if (!this.ThumbnailCache.TryGetValue(name, out byte[]? thumbnailBytes))
        {
            try
            {
                // Load from disk 
                var fileIdImage = new FileId(Area.User, Kind.Binary, Game.ThumbnailNameFromKey(name));
                byte[] imageBytes = this.fileManager.LoadBinary<byte[]>(fileIdImage);

                Debug.WriteLine("Thumbnail Loaded");
                this.ThumbnailCache.Add(name, imageBytes);
                return imageBytes;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Get Thumbnail, Exception thrown: " + ex);
                return null;
            }
        }

        return thumbnailBytes;
    }

    public bool LoadPuzzle(out Puzzle? puzzle)
    {
        puzzle = null; 
        if (this.Game is null)
        {
            return false;
        }

        try
        {
            // load from disk and deserialize 
            var fileId = new FileId(Area.User, Kind.JsonCompressed, this.Game.PuzzleName);
            var jsonTypeInfo = AppJsonContext.Default.Puzzle;
            puzzle = this.fileManager.Load<Puzzle>(fileId, jsonTypeInfo);
            puzzle.FinalizeAfterDeserialization(this.Logger);

            Debug.WriteLine("Puzzle Loaded");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Puzzle Load, Exception thrown: " + ex);
            return false;
        }
    }

    private void OnSavePuzzle()
    {
        if ((this.Game is null) || (this.Game.Puzzle is null))
        {
            return;
        }

        if (!this.IsPuzzleDirty)
        {
            return;
        }

        this.SavePuzzle();
    }

    #endregion Load and Save 
}
